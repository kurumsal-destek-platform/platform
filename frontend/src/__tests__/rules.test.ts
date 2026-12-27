import { describe, expect, it } from "vitest";
import { isSessionEnd, readCookie, type FormField } from "../api";
import { safePath } from "../auth";
import { niceMax } from "../components/charts";
import { cleanOptions, draftErrors, fieldKey, move, toPayload, validateAnswers, type TypeDraft } from "../forms";
import { groupSecret, isComplete, onlyDigits, placeDigits, recoveryFile, removeDigit } from "../mfa";
import { formatCell, rangeOf } from "../reports";
import { entraAuthority, entraTenant, splitDomains, ssoErrorText } from "../sso";
import { ticketStages } from "../tickets";

const field = (p: Partial<FormField>): FormField => ({ key: "a", label: "A", type: "text", required: false, ...p }) as FormField;

describe("talep formu kuralları", () => {
  it("zorunlu alan, sayı ve liste denetlenir", () => {
    const fields = [field({ key: "ad", required: true }), field({ key: "adet", type: "number" }), field({ key: "tur", type: "select", options: ["x", "y"] }), field({ key: "onay", type: "checkbox", required: true })];
    expect(Object.keys(validateAnswers(fields, { adet: "iki", tur: "z" }))).toEqual(["ad", "adet", "tur", "onay"]);
    expect(validateAnswers(fields, { ad: "Figma", adet: "2,5", tur: "x", onay: "true" })).toEqual({});
  });
  it("sunucuya yalnızca dolu cevaplar gider", () => {
    expect(toPayload([field({ key: "a" }), field({ key: "n", type: "number" }), field({ key: "c", type: "checkbox" })], { a: " ", n: "2,5", c: "" })).toEqual({ n: "2.5" });
  });
  it("alan anahtarı Türkçe addan üretilir ve çakışmaz", () => {
    expect(fieldKey("Lisans adı", [])).toBe("lisans_adi");
    expect(fieldKey("Lisans adı", ["lisans_adi"])).toBe("lisans_adi_2");
    expect(fieldKey("3. kişi", [])).toBe("alan_3_kisi");
  });
  it("eksik taslak kaydedilmez; sıralama sınır dışına çıkmaz", () => {
    const d = { name: "", fields: [field({ type: "select", options: ["tek", "tek "] })], approvalSteps: [{ kind: "user" }] } as unknown as TypeDraft;
    expect(draftErrors(d)).toHaveLength(3);
    expect(cleanOptions([" a", "a", ""])).toEqual(["a"]);
    expect(move([1, 2, 3], 0, 2)).toEqual([2, 3, 1]);
    expect(move([1, 2], 0, -1)).toEqual([1, 2]);
  });
});

describe("doğrulama kodu", () => {
  it("yapıştırma ve silme", () => {
    expect(onlyDigits("Kodunuz: 123-456")).toBe("123456");
    expect(placeDigits("", 0, "123 456")).toEqual({ code: "123456", focus: 5 });
    expect(placeDigits("12", 2, "3")).toEqual({ code: "123", focus: 3 });
    expect(removeDigit("123", 3)).toEqual({ code: "12", focus: 2 });
    expect(isComplete("12345")).toBe(false);
  });
  it("anahtar ve kurtarma dosyası", () => {
    expect(groupSecret("ABCDEFGHIJ")).toBe("ABCD EFGH IJ");
    expect(recoveryFile(["k1", "k2"], "a@b.c")).toContain("k1\r\nk2");
  });
});

describe("oturum", () => {
  it("çerez okunur", () => { expect(readCookie("esenn_csrf", "x=1; esenn_csrf=ab%3D")).toBe("ab="); expect(readCookie("yok", "x=1")).toBeNull(); });
  it("sadece 401 oturumu bitirir", () => { expect(isSessionEnd(401)).toBe(true); expect(isSessionEnd(500)).toBe(false); });
  it("giriş sonrası dış adrese gidilmez", () => {
    expect(safePath("/tickets?open=1")).toBe("/tickets?open=1");
    for (const p of ["//kotu.com", "/\\kotu.com", "https://kotu.com", "/login"]) expect(safePath(p)).toBeNull();
  });
  it("kurumsal giriş ayarları", () => {
    expect(entraTenant(entraAuthority("abc-1"))).toBe("abc-1");
    expect(splitDomains("@Anka.com, anka.com; b.com")).toEqual(["anka.com", "b.com"]);
    expect(ssoErrorText("bilinmeyen")).toMatch(/tamamlanamadı/);
  });
});

describe("talep yolu ve rapor", () => {
  it("duraklar duruma göre", () => {
    const at = (t: object) => ticketStages(t as never).find((s) => s.state === "current" || s.state === "failed")?.label;
    expect(at({ status: "pending_approval" })).toBe("Onayda");
    expect(at({ status: "closed", approvalStatus: "rejected" })).toBe("Onaylanmadı");
    expect(at({ status: "waiting", assigneeId: "1" })).toBe("Yanıt bekliyor");
    expect(at({ status: "open", approvalStatus: "approved" })).toBe("Onaylandı");
    expect(at({ status: "resolved" })).toBeUndefined();
  });
  it("dönem ve hücre biçimi", () => {
    expect(rangeOf("gecen", new Date(2027, 0, 4))).toEqual(["2026-12-01", "2026-12-31"]);
    expect(formatCell(0.875, "percent")).toBe("%87,5");
    expect(formatCell(null, "number")).toBe("—");
  });
  it("eksen tavanı verinin üstünde ve yuvarlak", () => { for (const v of [1, 7, 23, 140]) expect(niceMax(v)).toBeGreaterThanOrEqual(v); });
});
