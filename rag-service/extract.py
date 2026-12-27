"""Doküman içe aktarma: PDF / Word / metin / HTML → başlıklara göre bölümler.
Her bölüm bilgi bankasında ayrı bir makale olur (asistan kısa ve odaklı makalelerde daha iyi cevap verir).
Bölüm, başlık yolunu ("El kitabı > VPN > Mac") ve başladığı sayfayı taşır; asistan kaynağı bununla gösterir.
Tamamen yerel; dosya hiçbir dış servise gitmez."""

import html
import io
import re
import zipfile
from collections import Counter

MAX_SECTIONS = 60
MIN_BODY = 40  # bundan kısa bölümler bir öncekine eklenir
MAX_BODY = 6000  # çok uzun bölümler bölünür
MAX_PAGES = 500
MAX_UNZIPPED = 100 * 1024 * 1024  # sıkıştırılmış hâli küçük, açılınca belleği dolduran dosyaya karşı
MAX_CHARS = 2_000_000
_PAGE = "\x01"  # metnin içine konan sayfa işareti: "\x01" + sayfa no (yalnız başına bir satır)

# "1.", "2.3", "1)", "BÖLÜM 2", tamamı büyük harf kısa satırlar … başlık gibi görünür
HEADING_RE = re.compile(
    r"^((\d+(\.\d+){0,3}[.)]?)|(bölüm|kısım|madde|section|chapter)\s+\d+)\s+\S",
    re.IGNORECASE,
)


def tr_lower(s: str) -> str:
    return s.replace("I", "ı").replace("İ", "i").lower()


def tr_upper(s: str) -> str:
    return s.replace("i", "İ").replace("ı", "I").upper()


def tr_capitalize(s: str) -> str:
    low = tr_lower(s)
    return (
        ({"i": "İ", "ı": "I"}.get(low[:1], low[:1].upper()) + low[1:]) if low else low
    )


def _clean(s: str) -> str:
    s = s.replace("\r", "").replace("\x00", "").replace("­", "").replace("\x0c", "\n")
    s = re.sub(r"[ \t]+", " ", s)
    s = re.sub(r"(\w)-\n(\w)", r"\1\2", s)  # PDF'te satır sonu tirelemesi
    return re.sub(r"\n{3,}", "\n\n", s).strip()


def _looks_like_heading(line: str) -> bool:
    l = line.strip()
    if (
        not (3 <= len(l) <= 90)
        or l.endswith((".", ",", ";"))
        and not HEADING_RE.match(l)
    ):
        return False
    if HEADING_RE.match(l) and len(l) < 80:
        # "1) İnternetinizi kontrol edin." gibi madde adımlarını başlık sanma: başlıklar nokta ile bitmez, kısa olur
        return not l.endswith(".") and len(l.split()) <= 9
    letters = [c for c in l if c.isalpha()]
    return bool(
        letters
        and sum(c.isupper() for c in letters) / len(letters) > 0.8
        and len(l.split()) <= 8
    )


def _heading_level(line: str) -> int:
    if m := re.match(r"^(#{1,6})\s", line):
        return len(m.group(1))
    if m := re.match(r"^\d+((?:\.\d+)*)", line):
        return m.group(1).count(".") + 1
    return 1


class _Sections:
    """Satırları bölümlere toplar; her bölümün başlık yolunu ve sayfasını tutar."""

    def __init__(self, fallback: str):
        self.fallback, self.out = fallback, []
        self.stack: list[tuple[int, str]] = []
        self.page = self.start = None
        self.buf: list[str] = []

    def add(self, line: str):
        if line.startswith(_PAGE):
            self.page = int(line[1:])
            if self.buf:
                self.buf.append(line)  # uzun bölüm bölünürse devamının sayfası bilinsin
            return
        if line.strip() and not self.buf:
            self.start = self.page
        if line.strip() or self.buf:
            self.buf.append(line)

    def heading(self, title: str, level: int):
        self.flush()
        self.stack = [x for x in self.stack if x[0] < level] + [(level, title)]
        self.start = self.page

    def flush(self):
        body = "\n".join(self.buf).strip()
        if re.sub(rf"{_PAGE}\d+", "", body).strip():
            title = self.stack[-1][1] if self.stack else self.fallback
            self.out.append({"title": title, "body": body, "page": self.start, "path": [t for _, t in self.stack] or [title]})
        self.buf = []

    def done(self) -> list[dict]:
        self.flush()
        return self.out


def _split_text(text: str, fallback_title: str) -> list[dict]:
    lines = [l.rstrip() for l in _clean(text).split("\n")]
    sec = _Sections(fallback_title)
    for line in lines:
        l = line.strip()
        if l.startswith(_PAGE):
            sec.add(l)
        elif l and (re.match(r"^#{1,6}\s+\S", l) or _looks_like_heading(l)):
            sec.heading(re.sub(r"^#+\s*", "", l).rstrip(":# "), _heading_level(l))
        else:
            sec.add(line)
    return sec.done()


def _check_zip(data: bytes) -> None:
    try:
        with zipfile.ZipFile(io.BytesIO(data)) as z:
            infos = z.infolist()
            if "word/document.xml" not in z.namelist():
                raise ValueError("Dosya geçerli bir Word belgesi değil.")
            if len(infos) > 5000 or sum(i.file_size for i in infos) > MAX_UNZIPPED:
                raise ValueError("Belge açıldığında çok büyük; daha küçük parçalara bölün.")
    except zipfile.BadZipFile:
        raise ValueError("Word dosyası bozuk; yeniden kaydedip yükleyin.") from None


def _from_docx(data: bytes, fallback: str) -> list[dict]:
    import docx  # python-docx
    from docx.table import Table

    _check_zip(data)
    sec = _Sections(fallback)
    for block in docx.Document(io.BytesIO(data)).iter_inner_content():  # paragraf ve tablolar belgedeki sırasıyla
        if isinstance(block, Table):
            for r in block.rows:  # "a | b | c"; birleştirilmiş hücre tekrar yazılmaz
                cells = [c.text.strip().replace("\n", " ") for c in r.cells]
                sec.add(" | ".join(c for i, c in enumerate(cells) if i == 0 or c != cells[i - 1]))
            continue
        t = block.text.strip()
        style = (block.style.name or "").lower() if block.style is not None else ""
        if t and (style.startswith(("heading", "başlık")) or style == "title"):
            m = re.search(r"\d+", style)
            sec.heading(t, int(m.group()) if m else 0)
        elif t:
            numbered = block._p.pPr is not None and block._p.pPr.numPr is not None
            sec.add(f"- {t}" if numbered or "list" in style else t)
    sections = sec.done()
    # Hiç başlık stili kullanılmamışsa metin sezgisiyle böl
    if len(sections) == 1 and not sec.stack:
        return _split_text(sections[0]["body"], fallback)
    return sections


def _drop_running_lines(pages: list[str]) -> list[str]:
    """Her sayfada yinelenen üst/alt bilgi ("Şirket içi - Gizli", "Sayfa 3 / 12") içerik değildir."""
    if len(pages) < 3:
        return pages

    def key(line: str) -> str:
        line = " ".join(line.split())
        return re.sub(r"\d+", "#", line) if len(line) <= 40 else line  # sayfa numarası değişen kısa satırlar

    rows = [[l for l in p.split("\n") if l.strip()] for p in pages]
    edge = Counter(k for r in rows for k in {key(l) for l in [*r[:2], *r[-2:]]})
    common = {k for k, n in edge.items() if n >= 3 and n > len(pages) / 2 and len(k) <= 100}
    return ["\n".join(l for i, l in enumerate(r) if not ((i < 2 or i >= len(r) - 2) and key(l) in common)) for r in rows]


def _from_pdf(data: bytes, fallback: str) -> tuple[list[dict], int]:
    from pypdf import PdfReader

    if b"%PDF-" not in data[:1024]:
        raise ValueError("Dosya geçerli bir PDF değil.")
    r = PdfReader(io.BytesIO(data))
    if r.is_encrypted:
        try:
            r.decrypt("")
        except Exception:  # noqa: BLE001
            raise ValueError("PDF şifreli; şifresiz bir kopyasını yükleyin.") from None
    if len(r.pages) > MAX_PAGES:
        raise ValueError(f"PDF {len(r.pages)} sayfa; en fazla {MAX_PAGES} sayfalık bölümler hâlinde yükleyin.")
    pages = [p.extract_text() or "" for p in r.pages]
    if len("".join(pages).strip()) < 20:
        raise ValueError("PDF'te seçilebilir yazı yok (taranmış görüntü olabilir).")
    text = "\n".join(f"{_PAGE}{n}\n{t.replace(_PAGE, '')}" for n, t in enumerate(_drop_running_lines(pages), 1))
    return _split_text(text, fallback), len(pages)


def _decode(data: bytes) -> str:
    if data.startswith((b"\xff\xfe", b"\xfe\xff")):
        return data.decode("utf-16", errors="replace")
    if b"\x00" in data[:8192]:
        raise ValueError("Dosya metin dosyası değil.")
    try:
        return data.decode("utf-8-sig")
    except UnicodeDecodeError:
        return data.decode("cp1254", errors="replace")  # eski Windows metin dosyaları


def _from_html(data: bytes, fallback: str) -> list[dict]:
    s = _decode(data)
    s = re.sub(r"(?is)<(script|style).*?</\1>", "", s)
    s = re.sub(
        r"(?is)<h([1-4])[^>]*>(.*?)</h\1>",
        lambda m: "\n\n" + "#" * int(m.group(1)) + " " + " ".join(re.sub("<[^>]+>", "", m.group(2)).split()) + "\n",
        s,
    )
    s = re.sub(r"(?i)<(br|/p|/li|/div|/tr)[^>]*>", "\n", s)
    s = re.sub(r"(?i)<li[^>]*>", "- ", s)
    return _split_text(html.unescape(re.sub("<[^>]+>", "", s)), fallback)


def _title(raw: str) -> str:
    t = re.sub(r"^\d+(\.\d+)*[.)]?\s*", "", raw).strip() or raw
    return tr_capitalize(t) if t.isupper() and len(t) > 5 else t  # "VPN" gibi kısaltmaya dokunulmaz


def _normalize(sections: list[dict]) -> list[dict]:
    out: list[dict] = []
    doc_title = None

    def add(title, body, s, page):
        nos = [int(n) for n in re.findall(rf"{_PAGE}(\d+)", body)]
        text = _clean(re.sub(rf"{_PAGE}\d+\n?", "", body))
        if text:
            out.append({"title": title[:150], "body": text, "page": page, "section": " > ".join(map(_title, s["path"]))[:300]})
        return nos[-1] if nos else page

    for s in sections:
        body = _clean(s["body"])
        title = _title(s["title"])
        doc_title = doc_title or title
        # "Kurulum", "Güvenlik" gibi tek kelimelik başlık tek başına anlamsız: doküman başlığıyla birleştir
        if len(title.split()) == 1 and doc_title and title != doc_title:
            title = f"{doc_title}: {title}"
        if out and len(body) < MIN_BODY:
            out[-1]["body"] += f"\n\n{title}\n{re.sub(rf'{_PAGE}[0-9]+', '', body)}".rstrip()
            continue
        page = s["page"]
        while len(body) > MAX_BODY:  # çok uzun: paragraf sınırından böl
            cut = body.rfind("\n", 0, MAX_BODY)
            cut = cut if cut > MAX_BODY // 2 else MAX_BODY
            page = add(title, body[:cut], s, page)
            body = body[cut:].strip()
            title = title if title.endswith("(devam)") else f"{title} (devam)"
        add(title, body, s, page)
    return out


def extract(filename: str, data: bytes) -> dict:
    name = filename.rsplit("/", 1)[-1]
    base = (
        re.sub(r"\.[^.]+$", "", name).replace("_", " ").replace("-", " ").strip()
        or "Doküman"
    )
    ext = name.lower().rsplit(".", 1)[-1] if "." in name else ""
    pages = None
    if ext == "pdf":
        sections, pages = _from_pdf(data, base)
    elif ext == "docx":
        sections = _from_docx(data, base)
    elif ext in ("txt", "md", "markdown", "csv", "log"):
        sections = _split_text(_decode(data).replace(_PAGE, ""), base)
    elif ext in ("html", "htm"):
        sections = _from_html(data, base)
    elif ext == "doc":
        raise ValueError(
            "Eski .doc biçimi desteklenmiyor; Word'de 'Farklı kaydet → .docx' yapın."
        )
    else:
        raise ValueError(
            f"Desteklenmeyen dosya türü: .{ext or '?'} (PDF, DOCX, TXT, MD, HTML desteklenir)"
        )
    sections = _normalize(sections)
    if not sections:
        raise ValueError("Dokümanda okunabilir metin bulunamadı.")
    if sum(len(s["body"]) for s in sections) > MAX_CHARS:
        raise ValueError("Belge çok uzun; daha küçük parçalara bölün.")
    return {
        "file": name,
        "pages": pages,
        "sections": sections[:MAX_SECTIONS],
        # Sessizce kesilmesin: sınırı aşan bölüm varsa yükleyen kişi görür
        "truncated": max(0, len(sections) - MAX_SECTIONS),
        "characters": sum(len(s["body"]) for s in sections[:MAX_SECTIONS]),
    }
