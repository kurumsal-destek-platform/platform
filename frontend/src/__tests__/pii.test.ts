import { describe, expect, it } from "vitest";
import { maskPii, scanPii } from "../pii";

describe("KVKK veri kalkanı", () => {
  it("geçerli TC kimlik no gizlenir, rastgele sayı gizlenmez", () => {
    expect(maskPii("TC: 10000000146")).toBe("TC: •••••••••46");
    expect(maskPii("Sipariş 12345678901")).toBe("Sipariş 12345678901");
  });
  it("kart ve IBAN", () => {
    expect(maskPii("kart 4111 1111 1111 1111")).toBe("kart •••• •••• •••• 1111");
    expect(maskPii("TR33 0006 1005 1978 6457 8413 26")).toBe("TR•• •••• •••• •••• •••• 1326");
    expect(scanPii("TR330006100519786457841327")).toHaveLength(0);
  });
  it("şifre; yanlış pozitif yok", () => {
    expect(maskPii("şifre: Yaz2024! ama")).toBe("şifre: [gizlendi] ama");
    expect(maskPii("şifrem Ankara06 olmadı")).toBe("şifrem [gizlendi] olmadı");
    expect(scanPii("Şifremi unuttum, şifre sıfırlama gelmedi")).toHaveLength(0);
    expect(scanPii("şifrem çalışmıyor")).toHaveLength(0);
  });
  // Örnekler rag-service/tests/test_pii.py ile aynı
  it.each([
    "Yönetici şifresi gerekmez.", "Kullanıcı adı ya da şifre yanlıştır. Portaldan yenileyin.", "Şifrem neden çalışmıyor?",
    "Şifre 180 günde bir değiştirilir.", "Parola 128 karakter olabilir.", "Yeni şifre belirleyin...",
    "Yeni şifre e-postayla gelir.", "Misafir şifresi Wi-Fi ekranında yazar.",
  ])("zararsız cümle gizlenmez: %s", (text) => expect(maskPii(text)).toBe(text));
  it.each([
    ["şifrem Abc123.", "Abc123"], ["şifre Yaz2024! çalışmıyor", "Yaz2024"], ["parola gizli.kelime", "gizli.kelime"],
    ["yönetici şifresi 'Delta-Root'.", "Delta-Root"], ["şifre: gerekmez.", "gerekmez"], ["pin 482913", "482913"], ["PIN kodu 180", "180"],
    ["şifre de Kedi_99", "Kedi_99"], ["şifrem Kedicik!", "Kedicik"], ["şifrem e-posta123", "posta123"], ["şifre wi-fi!2024", "2024"],
  ])("gerçek şifre gizlenir: %s", (text, secret) => expect(maskPii(text)).not.toContain(secret));
  it("telefon sadece uyarı", () => {
    const f = scanPii("0532 123 45 67");
    expect(f).toHaveLength(1);
    expect(f[0].masked).toBe(false);
    expect(maskPii("0532 123 45 67")).toBe("0532 123 45 67");
  });
});
