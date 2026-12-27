// KVKK veri kalkanı (tarayıcı tarafı): yazarken uyarır. Asıl maskeleme sunucuda yapılır (backend PiiShield);
// bu kopya kullanıcıya "gönderince gizlenecek" demek ve isterse hemen gizlemesi için.
export type PiiType = "tc" | "card" | "iban" | "password" | "phone";
export interface PiiFinding { type: PiiType; start: number; end: number; masked: boolean }

export const PII_LABEL: Record<PiiType, string> = {
  tc: "TC kimlik no", card: "kart numarası", iban: "IBAN", password: "şifre", phone: "telefon numarası",
};

const TC = /(?<!\d)[1-9]\d{10}(?!\d)/g;
const CARD = /(?<![\d-])\d(?:[ -]?\d){12,18}(?![\d-])/g;
const IBAN = /\b[A-Z]{2}\d{2} ?[A-Z0-9]{4}(?: ?\d{4}){2,7}(?: ?\d{1,3})?\b/gi;
// JS'de \b Türkçe harfleri tanımaz; kelime sınırı harf olmayan karakterle belirlenir
// Cümle sonundaki nokta/soru işareti simge sayılmaz ("şifresi gerekmez."), süre ve uzunluk da şifre değildir ("şifre 180 günde bir").
// Kural rag-service/pii.py ve backend PiiShield ile aynıdır; biri değişirse üçü birlikte güncellenir.
const PWD = /(?<![\p{L}\d])(?:şifre(?:si|m|miz)?|parola(?:sı|m)?|password|passwd|pwd|pin(?: kodu?)?)(?![\p{L}\d])\s*(?:[:=]\s*|(?:de|da|ise|şu|is)?\s+(?!(?:e-posta|wi-fi)\p{L}*[.?]?(?:\s|$)|\d{3}\s+(?:gün|hafta|ay|yıl|saat|dakika|saniye|karakter|hane|kez|kere|defa))(?=\S*(?:[\d!@#$%^&*_+]|[.?-][\p{L}\d_])))([^\s,;]{3,64})/giu;
const PHONE = /(?<!\d)(?:\+?90[\s-]?|0)?\(?5\d{2}\)?[\s-]?\d{3}[\s-]?\d{2}[\s-]?\d{2}(?!\d)/g;

const digits = (s: string) => s.replace(/\D/g, "");

export function validTc(s: string): boolean {
  if (!/^[1-9]\d{10}$/.test(s)) return false;
  const d = [...s].map(Number);
  if ((((d[0] + d[2] + d[4] + d[6] + d[8]) * 7 - (d[1] + d[3] + d[5] + d[7])) % 10 + 10) % 10 !== d[9]) return false;
  return d.slice(0, 10).reduce((a, b) => a + b, 0) % 10 === d[10];
}

export function luhn(ds: string): boolean {
  if (ds.length < 13 || ds.length > 19 || new Set(ds).size === 1) return false;
  let sum = 0;
  [...ds].reverse().forEach((c, i) => { let n = +c; if (i % 2) { n *= 2; if (n > 9) n -= 9; } sum += n; });
  return sum % 10 === 0;
}

export function validIban(raw: string): boolean {
  const s = raw.replace(/ /g, "").toUpperCase();
  if (s.length < 15 || s.length > 34 || (s.startsWith("TR") && s.length !== 26)) return false;
  const r = s.slice(4) + s.slice(0, 4);
  let rem = 0;
  for (const c of r) {
    const v = /\d/.test(c) ? c : String(c.charCodeAt(0) - 55);
    for (const ch of v) rem = (rem * 10 + +ch) % 97;
  }
  return rem === 1;
}

export function scanPii(text: string): PiiFinding[] {
  const out: PiiFinding[] = [];
  const add = (type: PiiType, start: number, end: number, masked = true) => {
    if (out.every((f) => end <= f.start || start >= f.end)) out.push({ type, start, end, masked });
  };
  if (!text) return out;
  for (const m of text.matchAll(PWD)) { const v = m[1]; const s = m.index! + m[0].length - v.length; add("password", s, s + v.length); }
  for (const m of text.matchAll(IBAN)) if (validIban(m[0])) add("iban", m.index!, m.index! + m[0].length);
  for (const m of text.matchAll(CARD)) if (luhn(digits(m[0]))) add("card", m.index!, m.index! + m[0].length);
  for (const m of text.matchAll(TC)) if (validTc(m[0])) add("tc", m.index!, m.index! + m[0].length);
  for (const m of text.matchAll(PHONE)) add("phone", m.index!, m.index! + m[0].length, false);
  return out.sort((a, b) => a.start - b.start);
}

function maskValue(type: PiiType, v: string): string {
  if (type === "password") return "[gizlendi]";
  if (type === "tc") return "•".repeat(9) + v.slice(-2);
  if (type === "card") return "•••• •••• •••• " + digits(v).slice(-4);
  if (type === "iban") { const c = v.replace(/ /g, ""); return c.slice(0, 2).toUpperCase() + "•• •••• •••• •••• •••• " + c.slice(-4); }
  return v;
}

export function maskPii(text: string): string {
  let out = text;
  for (const f of scanPii(text).filter((x) => x.masked).reverse())
    out = out.slice(0, f.start) + maskValue(f.type, text.slice(f.start, f.end)) + out.slice(f.end);
  return out;
}
