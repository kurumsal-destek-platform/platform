"""KVKK veri kalkanı (RAG tarafı): yapay zekâya giden ve indekslenen metinlerde
TC kimlik no, kart, IBAN ve şifre maskelenir. Backend'deki PiiShield ile aynı kurallar.

Backend kayıt anında zaten maskeler; bu katman ikinci kalkandır: kalkan açılmadan önce
kaydedilmiş eski veriler ve geçmiş sohbet de modele, embedding'e ve cevaba sızmaz.
"""

import re

_TC = re.compile(r"(?<!\d)[1-9]\d{10}(?!\d)")
_CARD = re.compile(r"(?<![\d-])\d(?:[ -]?\d){12,18}(?![\d-])")
_IBAN = re.compile(r"\b[A-Z]{2}\d{2} ?[A-Z0-9]{4}(?: ?\d{4}){2,7}(?: ?\d{1,3})?\b", re.IGNORECASE)
# Cümle sonundaki nokta/soru işareti simge sayılmaz ("şifresi gerekmez."), süre ve uzunluk da şifre değildir ("şifre 180 günde bir")
_PWD = re.compile(
    r"(?P<k>\b(?:şifre(?:si|m|miz)?|parola(?:sı|m)?|password|passwd|pwd|pin(?: kodu?)?)\b)"
    r"\s*(?:[:=]\s*|(?:de|da|ise|şu|is)?\s+(?!(?:e-posta|wi-fi)[^\W\d_]*[.?]?(?:\s|$)|\d{3}\s+(?:gün|hafta|ay|yıl|saat|dakika|saniye|karakter|hane|kez|kere|defa))(?=\S*(?:[\d!@#$%^&*_+]|[.?-]\w)))(?P<v>[^\s,;]{3,64})",
    re.IGNORECASE,
)


def valid_tc(s: str) -> bool:
    if len(s) != 11 or not s.isdigit() or s[0] == "0":
        return False
    d = [int(c) for c in s]
    if ((d[0] + d[2] + d[4] + d[6] + d[8]) * 7 - (d[1] + d[3] + d[5] + d[7])) % 10 != d[9]:
        return False
    return sum(d[:10]) % 10 == d[10]


def luhn(digits: str) -> bool:
    if not 13 <= len(digits) <= 19 or len(set(digits)) == 1:
        return False
    total = 0
    for i, ch in enumerate(reversed(digits)):
        n = int(ch)
        if i % 2:
            n = n * 2 - 9 if n > 4 else n * 2
        total += n
    return total % 10 == 0


def valid_iban(raw: str) -> bool:
    s = raw.replace(" ", "").upper()
    if not 15 <= len(s) <= 34 or (s.startswith("TR") and len(s) != 26):
        return False
    r = s[4:] + s[:4]
    if not r.isalnum():
        return False
    return int("".join(str(int(c, 36)) for c in r)) % 97 == 1


def _digits(s: str) -> str:
    return "".join(c for c in s if c.isdigit())


def scan(text: str | None) -> list[tuple[str, int, int]]:
    """(tür, başlangıç, bitiş) listesi; çakışan bulgulardan ilk bulunan kazanır."""
    if not text:
        return []
    found: list[tuple[str, int, int]] = []

    def add(kind: str, a: int, b: int) -> None:
        if all(b <= x or a >= y for _, x, y in found):
            found.append((kind, a, b))

    for m in _PWD.finditer(text):
        add("password", m.start("v"), m.end("v"))
    for m in _IBAN.finditer(text):
        if valid_iban(m.group()):
            add("iban", m.start(), m.end())
    for m in _CARD.finditer(text):
        if luhn(_digits(m.group())):
            add("card", m.start(), m.end())
    for m in _TC.finditer(text):
        if valid_tc(m.group()):
            add("tc", m.start(), m.end())
    return sorted(found, key=lambda f: f[1])


def _masked(kind: str, v: str) -> str:
    if kind == "password":
        return "[gizlendi]"
    if kind == "tc":
        return "•" * 9 + v[-2:]
    if kind == "card":
        return "•••• •••• •••• " + _digits(v)[-4:]
    compact = v.replace(" ", "")
    return compact[:2].upper() + "•• •••• •••• •••• •••• " + compact[-4:]


def mask(text: str | None) -> str:
    if not text:
        return text or ""
    out = text
    for kind, a, b in reversed(scan(text)):
        out = out[:a] + _masked(kind, text[a:b]) + out[b:]
    return out
