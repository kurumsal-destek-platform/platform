// İki adımlı doğrulama kod alanının ekrandan bağımsız kuralları
export const CODE_LENGTH = 6;

// "123 456", "123-456" ya da "Kodunuz: 123456" yapıştırılınca sadece rakamlar kalır
export const onlyDigits = (s: string) => s.replace(/\D/g, "").slice(0, CODE_LENGTH);

// i. kutuya yazılan/yapıştırılan metni koda yerleştirir; imlecin gideceği kutuyu da döner
export function placeDigits(current: string, index: number, input: string): { code: string; focus: number } {
  const digits = input.replace(/\D/g, "");
  if (!digits) return { code: current, focus: index };
  if (digits.length >= CODE_LENGTH) return { code: digits.slice(0, CODE_LENGTH), focus: CODE_LENGTH - 1 };
  const at = Math.min(index, current.length);   // arada boşluk kalmasın
  const code = (current.slice(0, at) + digits + current.slice(at + digits.length)).slice(0, CODE_LENGTH);
  return { code, focus: Math.min(at + digits.length, CODE_LENGTH - 1) };
}

export function removeDigit(current: string, index: number): { code: string; focus: number } {
  const at = index < current.length ? index : current.length - 1;
  if (at < 0) return { code: "", focus: 0 };
  return { code: current.slice(0, at) + current.slice(at + 1), focus: Math.max(0, at === index ? at - (index > 0 ? 1 : 0) : at) };
}

export const isComplete = (code: string) => new RegExp(`^\\d{${CODE_LENGTH}}$`).test(code);

// Elle girilen anahtar dörderli gruplar hâlinde okunur: ABCD EFGH …
export const groupSecret = (secret: string) => secret.replace(/\s/g, "").replace(/(.{4})(?=.)/g, "$1 ");

export function recoveryFile(codes: string[], email?: string): string {
  return ["ESENN kurtarma kodları", email ? `Hesap: ${email}` : "", `Oluşturma: ${new Date().toLocaleString("tr-TR")}`, "",
    ...codes, "", "Her kod bir kez kullanılır. Telefonunuza ulaşamazsanız giriş ekranında \"Kurtarma kodu kullan\" deyin."].filter((x, i) => x || i > 2).join("\r\n");
}
