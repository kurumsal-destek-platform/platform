"""Uydurma denetimi: modelin yazdığı metindeki her sayı ve çoğu kelime, ona verilen veride geçmek zorunda."""

import re

from retrieval import tokens, tr_lower

_NUM = re.compile(r"\d+(?:[.,]\d+)*")
# Yazıyla sayı ve belirsiz oranlar: rakam denetiminden kaçamasın. "bir" hariç (çoğunlukla "bir talep" anlamında belgisiz).
_WORD_NUM = {
    "iki": 2, "üç": 3, "dört": 4, "beş": 5, "altı": 6, "yedi": 7, "sekiz": 8, "dokuz": 9, "on": 10,
    "yirmi": 20, "otuz": 30, "kırk": 40, "elli": 50, "altmış": 60, "yetmiş": 70, "seksen": 80, "doksan": 90,
    "yüz": 100, "bin": 1000,
}  # fmt: skip
_VAGUE = ("yarısı", "yarıdan", "çeyreği", "üçte", "dörtte", "katı", "katına")


def parse_number(s: str) -> float:
    """Türkçe yazım: 1.234 = binlik, 3,5 = ondalık; 3.5 de ondalık kabul edilir."""
    s = s.strip(".,")
    if "," in s:
        return float(s.replace(".", "").replace(",", ".", 1).replace(",", ""))
    if re.fullmatch(r"\d{1,3}(\.\d{3})+", s):
        return float(s.replace(".", ""))
    parts = s.split(".")
    return float(parts[0] + "." + "".join(parts[1:])) if len(parts) > 1 else float(s)


def numbers(text: str, words: bool = True) -> list[float]:
    out = [parse_number(m) for m in _NUM.findall(text)]
    if words:
        out += [float(_WORD_NUM[w]) for w in re.findall(r"\w+", tr_lower(text)) if w in _WORD_NUM]
    return out


def invented_numbers(text: str, allowed: set[float]) -> list[float]:
    """Metinde olup izin verilen kümede olmayan sayılar. Boşsa metin sayı bakımından güvenli."""
    bad = [n for n in numbers(text) if not any(abs(n - a) < 1e-6 for a in allowed)]
    if any(v in tr_lower(text) for v in _VAGUE):
        bad.append(float("nan"))  # "yarısı" gibi hesap iddiası: doğrulanamaz
    return bad


def coverage(text: str, source: str) -> float:
    """Metindeki anlamlı kelime köklerinin ne kadarı kaynakta geçiyor (0-1)."""
    t = set(tokens(text))
    return len(t & set(tokens(source))) / len(t) if t else 0.0
