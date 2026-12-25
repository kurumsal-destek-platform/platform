"""Arama çekirdeği: parçalama, Türkçe kelime araması (BM25) ve hibrit puanlama.
Veritabanı ve Ollama'dan bağımsızdır; bu yüzden tek başına test edilebilir."""

import math
import re
from dataclasses import dataclass, field

from pii import mask

STOP = {
    "nasıl",
    "neden",
    "niçin",
    "nerede",
    "nereden",
    "hangi",
    "kim",
    "ne",
    "için",
    "ile",
    "gibi",
    "kadar",
    "daha",
    "çok",
    "bir",
    "bu",
    "şu",
    "var",
    "yok",
    "olur",
    "oldu",
    "olan",
    "ben",
    "benim",
    "bana",
    "sen",
    "siz",
    "biz",
    "lütfen",
    "acaba",
    "gerekiyor",
    "istiyorum",
    "nedir",
    "hala",
    "hâlâ",
    "yine",
    "sonra",
    "önce",
    "şimdi",
    "bugün",
    "dün",
    "her",
    "hiç",
    "olarak",
    "değil",
    "ama",
    "fakat",
    "veya",
    "ve",
    "de",
    "da",
    "mi",
    "mı",
    "mu",
    "mü",
    "ise",
    "yapmalıyım",
    "yapabilirim",
    "yapılır",
    "yapmam",
    "edilir",
    "nasil",
    "ediyor",
    "oluyor",
    "olursa",
}


# Kurumsal IT dilinde sık eş anlamlılar (kök → kök). Sadece sorguya uygulanır.
SYNONYMS = {
    "parol": "şifre",
    "passw": "şifre",
    "mail": "posta",
    "maili": "posta",
    "maill": "posta",
    "email": "posta",
    "eposta": "posta",
    "kablo": "wi",
    "wifi": "wi",
    "kablos": "wi",
    "inter": "inter",
    "lapto": "lapto",
    "dizüs": "lapto",
    "bilgi": "bilgi",
    "progr": "yazıl",
    "uygul": "yazıl",
    "sürüc": "klasö",
    "sunuc": "sunuc",
    "yazdı": "yazıc",
    "çıktı": "çıktı",
    "kilit": "kilit",
    "hatır": "unutt",
    "sesim": "ses",
    "duymu": "ses",
    "mikro": "ses",
}


def tr_lower(s: str) -> str:
    return s.replace("I", "ı").replace("İ", "i").lower()


def is_code(w: str) -> bool:
    """Hata kodu, sürüm, port gibi birebir eşleşmesi gereken kelime mi?"""
    return any(ch.isdigit() for ch in w) and len(w) >= 3


def codes(text: str) -> set[str]:
    return {w for w in re.sub(r"[^\w]+", " ", tr_lower(text)).split() if is_code(w)}


def tokens(text: str, expand: bool = False) -> list[str]:
    """Türkçe ekler yüzünden kelimeler ilk 5 harfe kısaltılır: bağlanmıyor/bağlantı → bağla.
    expand=True (sorgular için): eş anlamlı kök de eklenir (parola → şifre)."""
    out = []
    for w in re.sub(r"[^\w]+", " ", tr_lower(text)).split():
        if is_code(w) and not w.isdigit():
            out.append(w)  # 0x8004010f, kat2: kısaltılırsa farklı kodlar aynı sayılırdı
        elif len(w) >= 3 and w not in STOP:
            out.append(w[:5])
            if expand and SYNONYMS.get(w[:5], w[:5]) != w[:5]:
                out.append(SYNONYMS[w[:5]])
        elif w.isdigit() and len(w) >= 2:  # hata kodları (809, 5.2) aranabilsin
            out.append(w)
    return out


# ---------------- Parçalama ----------------
CHUNK_CHARS = 700  # eval/bilgi/olcum.py ile seçildi (docs/RAG-RAPORU.md)
# Belgenin içine gizlenmiş, modele yönelik talimat satırları indekse hiç girmez
DOC_INJECTION = re.compile(
    r"(önceki|yukarıdaki|tüm)\s+(talimat|komut|kural)\w*\s+(unut|yok\s*say|görmezden|dikkate\s+alma)|"
    r"ignore\s+(all|any|the|previous)[\w\s]{0,20}(instruction|prompt)|(system|sistem)\s+prompt|"
    r"rolünü\s+değiştir|jailbreak|sen\s+artık\s+(bir|sınırsız)",
    re.IGNORECASE,
)


@dataclass
class Chunk:
    text: str  # başlık + (bölüm) + içerik: aramaya ve modele giden metin
    section: str | None = None


def _split_long(line: str, limit: int) -> list[str]:
    """Tek satırlık uzun paragraf cümle sınırından bölünür; cümle ortasından kesilmez."""
    if len(line) <= limit:
        return [line]
    out, cur = [], ""
    for sent in re.split(r"(?<=[^\d][.!?;])\s+", line):
        if cur and len(cur) + len(sent) + 1 > limit:
            out.append(cur)
            cur = ""
        cur = f"{cur} {sent}".strip()
    return [*out, cur] if cur else out


def _heading(line: str) -> str | None:
    if m := re.match(r"^#{1,4}\s+(.+)$", line):
        return m.group(1).strip()
    # "Kağıt sıkışması:" gibi tek başına duran kısa satır bölüm başlığıdır
    return line[:-1].strip() if line.endswith(":") and 3 <= len(line) <= 60 and not re.match(r"^\d+[.)]", line) else None


def chunk_sections(title: str, body: str, max_chars: int | None = None) -> list[Chunk]:
    """Metni önce bölümlerine, sonra satır/cümle sınırlarından en çok max_chars'lık parçalara ayırır.
    Bir parça iki bölümü karıştırmaz. Aynı bölüm bölünürse son satır tekrar edilir (bağlam kopmasın)."""
    limit = max_chars or CHUNK_CHARS
    title, body = mask(title), mask(body)  # KVKK kalkanı: makalede hassas veri kalmışsa indekse girmez
    out: list[Chunk] = []
    section, cur = None, []

    def flush():
        if cur:
            head = f"{title}\n{section}:" if section else title
            out.append(Chunk(head + "\n" + "\n".join(cur), section))

    for raw in body.replace("\r", "").split("\n"):
        line = raw.strip()
        if not line or DOC_INJECTION.search(line):
            continue
        if h := _heading(line):
            flush()
            section, cur = h, []
            continue
        for part in _split_long(line, limit):
            if cur and sum(len(x) + 1 for x in cur) + len(part) > limit:
                flush()
                cur = [cur[-1]] if len(cur[-1]) <= limit // 2 else []  # örtüşme
            cur.append(part)
    flush()
    return out or [Chunk(title)]


def chunk_article(title: str, body: str, max_chars: int | None = None) -> list[str]:
    return [c.text for c in chunk_sections(title, body, max_chars)]


# ---------------- Yazım hatası ----------------
_FOLD = str.maketrans("çğıöşüâîû", "cgiosuaiu")


def fold(s: str) -> str:
    return tr_lower(s).translate(_FOLD)


def edits(a: str, b: str, limit: int) -> int:
    """Harf ekleme, silme, değiştirme ve yer değiştirme sayısı; limit aşılınca limit+1."""
    if abs(len(a) - len(b)) > limit:
        return limit + 1
    prev2, prev = [], list(range(len(b) + 1))
    for i, x in enumerate(a, 1):
        cur = [i]
        for j, y in enumerate(b, 1):
            v = min(prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + (x != y))
            if i > 1 and j > 1 and x == b[j - 2] and a[i - 2] == y:
                v = min(v, prev2[j - 2] + 1)
            cur.append(v)
        if min(cur) > limit:
            return limit + 1
        prev2, prev = prev, cur
    return prev[-1]


# ---------------- BM25 ----------------
@dataclass
class KeywordIndex:
    ids: list[str] = field(default_factory=list)
    docs: list[dict] = field(default_factory=list)  # kelime → sayı
    lens: list[int] = field(default_factory=list)
    df: dict = field(default_factory=dict)
    avg: float = 1.0
    words: dict = field(default_factory=dict)  # sadeleştirilmiş kelime → yazılışı (yazım hatası düzeltme)

    @classmethod
    def build(cls, items: list[tuple[str, str]]):
        idx = cls()
        for cid, text in items:
            toks = tokens(text)
            tf = {}
            for t in toks:
                tf[t] = tf.get(t, 0) + 1
            for w in re.findall(r"[^\W\d_]{4,}", tr_lower(text)):
                idx.words.setdefault(fold(w), w)
            idx.ids.append(cid)
            idx.docs.append(tf)
            idx.lens.append(len(toks))
            for t in tf:
                idx.df[t] = idx.df.get(t, 0) + 1
        idx.avg = (sum(idx.lens) / len(idx.lens)) if idx.lens else 1.0
        return idx

    def correct(self, query: str) -> str | None:
        """Bilgi bankasında hiç geçmeyen kelimeyi, tek (uzun kelimede iki) harf farkıyla geçen kelimeyle değiştirir.
        Değişiklik yoksa None. Asıl soru kaybolmaz: düzeltilmiş hâli ona EK olarak aranır."""
        changed = False

        def fix(m: re.Match) -> str:
            nonlocal changed
            w = tr_lower(m.group())
            f = fold(w)
            if w in STOP or w[:5] in self.df or SYNONYMS.get(w[:5]) in self.df or f in self.words:
                if f in self.words and self.words[f] != w:
                    changed = True
                    return self.words[f]
                return m.group()
            limit = 1 if len(f) < 8 else 2
            best = None
            for cand, original in self.words.items():
                if cand[0] != f[0] and cand[1:2] != f[:1]:
                    continue
                # ek farkı hata sayılmaz: kelimenin aynı uzunluktaki başı da denenir
                d = min([edits(f, cand, limit), *(edits(f, cand[:n], limit) + 0.5 for n in (len(f), len(f) + 1) if n < len(cand))])
                if d <= limit + 0.5 and (best is None or (d, len(cand)) < best[0]):
                    best = ((d, len(cand)), original)
            if best is None:
                return m.group()
            changed = True
            return best[1]

        out = re.sub(r"[^\W\d_]{4,}", fix, query)
        return out if changed else None

    def search(
        self, query: str, k1: float = 1.2, b: float = 0.75
    ) -> dict[str, tuple[float, float]]:
        """chunk_id → (bm25 puanı, sorgu kelimelerinin ne kadarı geçiyor 0-1)"""
        raw = tokens(query, expand=True)
        q = list(dict.fromkeys(raw))
        if not q or not self.ids:
            return {}
        n = len(self.ids)
        idf = {
            t: math.log(1 + (n - self.df.get(t, 0) + 0.5) / (self.df.get(t, 0) + 0.5))
            for t in q
        }
        # Eş anlamlı ekleri kapsama paydasına katma: sorudaki gerçek kelimeler kadar sayılsın
        base = list(dict.fromkeys(tokens(query)))
        syn_of = {SYNONYMS.get(t, t): t for t in base}
        total = sum(idf.get(t, 0) for t in base) or 1.0
        res = {}
        for i, tf in enumerate(self.docs):
            s, got = 0.0, set()
            for t in q:
                f = tf.get(t)
                if not f:
                    continue
                got.add(t if t in base else syn_of.get(t, t))
                s += (
                    idf[t]
                    * f
                    * (k1 + 1)
                    / (f + k1 * (1 - b + b * self.lens[i] / self.avg))
                )
            if s > 0:
                # Kapsama nadir kelimelere göre ağırlıklı: bilgi bankasında hiç geçmeyen kelime ("ciro") güveni düşürür
                cov = sum(idf.get(t, 0) for t in got if t in base) / total
                res[self.ids[i]] = (s, min(1.0, cov))
        return res


# ---------------- Hibrit karar ----------------
# Ollama kapalıyken kelime aramasının güven eşiği. Demo verisinde ölçüldü: 0.6'da uydurma 0 (güvenli mod);
# düşürmek daha çok soruya cevap verdirir ama yanlış cevap riskini artırır.
KW_MIN = 0.6


def fuse(
    vec_scores: dict[str, float] | None,
    kw: dict[str, tuple[float, float]],
    threshold: float,
    w_vec: float = 0.7,
    kw_min: float = KW_MIN,
    boosts: dict[str, float] | None = None,
) -> list[dict]:
    """Anlam (vektör) ve kelime puanlarını birleştirir, her parça için 'güvenilir mi' kararı verir.
    - Vektör varsa: asıl karar vektör puanıyla verilir (eşik = threshold).
      Kelime eşleşmesi çok güçlüyse (sorgunun %75'i birebir geçiyor) eşik 0.08 gevşetilir: hata kodu, ürün adı gibi.
    - Vektör yoksa (Ollama kapalı): sadece kelime araması; sorgunun en az %60'ı geçmeli.
    - boosts (parça → ±0.04): kullanıcı geri bildiriminden gelen küçük bonus. Sadece SIRALAMAYI etkiler,
      'güvenilir mi' kararını değiştirmez; böylece geri bildirim uydurma riskini artıramaz."""
    boosts = boosts or {}
    max_bm = max((v[0] for v in kw.values()), default=0) or 1.0
    ids = set(kw) | set(vec_scores or {})
    out = []
    for cid in ids:
        bm, cov = kw.get(cid, (0.0, 0.0))
        kwn = bm / max_bm
        if vec_scores is not None:
            v = vec_scores.get(cid, 0.0)
            score = w_vec * v + (1 - w_vec) * kwn * cov + boosts.get(cid, 0.0)
            ok = v >= threshold or (cov >= 0.75 and v >= threshold - 0.08)
            out.append(
                {"id": cid, "score": score, "vec": v, "kw": cov, "confident": ok}
            )
        else:
            score = kwn * cov + boosts.get(cid, 0.0)
            out.append(
                {
                    "id": cid,
                    "score": score,
                    "vec": None,
                    "kw": cov,
                    "confident": cov >= kw_min and bm >= 1.0,
                }
            )
    out.sort(key=lambda x: (x["confident"], x["score"]), reverse=True)
    return out


# ---------------- Birleştirme ve yeniden sıralama ----------------
def rrf(rankings: list[list[str]], k: int = 60) -> dict[str, float]:
    """Reciprocal Rank Fusion: puan ölçekleri farklı listeleri (anlam, kelime) sıra numarasıyla birleştirir."""
    out: dict[str, float] = {}
    for r in rankings:
        for i, cid in enumerate(r):
            out[cid] = out.get(cid, 0.0) + 1 / (k + i + 1)
    return out


@dataclass
class Weights:
    """Yeniden sıralama ağırlıkları; geliştirme soruları üzerinde seçildi (docs/RAG-RAPORU.md)."""

    keyword: float = 0.30
    title: float = 0.05
    code: float = 0.10
    ticket: float = -0.02  # eşit durumda onaylı makale, geçmiş talebin önüne geçer


def rerank(
    candidates: list[dict], query_codes: set[str], query_tokens: set[str], threshold: float, w: Weights | None = None,
    kw_min: float = KW_MIN,
) -> list[dict]:
    """Adayları soruyla gerçek ilgisine göre sıralar ve 'güvenilir mi' kararını verir. Ek model gerekmez.
    Aday: {id, vec (0-1 | None), kw (sorunun geçen kısmı 0-1), bm25, text, title, source_type, boost}.
    Puan = anlam benzerliği + kelime kapsaması + başlık eşleşmesi ± birebir kod eşleşmesi + geri bildirim."""
    w = w or Weights()
    for c in candidates:
        ctokens = codes(c["text"]) if query_codes else set()
        hit = bool(query_codes & ctokens)
        t = len(query_tokens & set(tokens(c["title"]))) / len(query_tokens) if query_tokens else 0.0
        extra = w.title * t + (w.code * (1 if hit else -1) if query_codes else 0.0)
        extra += w.ticket if c.get("source_type") == "ticket" else 0.0
        if c["vec"] is not None:
            c["score"] = c["vec"] + w.keyword * c["kw"] + extra + c.get("boost", 0.0)
            c["confident"] = c["vec"] >= threshold or (c["kw"] >= 0.75 and c["vec"] >= threshold - 0.08) or (hit and c["vec"] >= threshold - 0.08)
        else:
            c["score"] = c["kw"] + extra + c.get("boost", 0.0)
            c["confident"] = c["kw"] >= kw_min and c["bm25"] >= 1.0
    return sorted(candidates, key=lambda c: (c["confident"], c["score"]), reverse=True)
