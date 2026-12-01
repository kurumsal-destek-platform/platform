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
  it("telefon sadece uyarı", () => {
    const f = scanPii("0532 123 45 67");
    expect(f).toHaveLength(1);
    expect(f[0].masked).toBe(false);
    expect(maskPii("0532 123 45 67")).toBe("0532 123 45 67");
  });
});
