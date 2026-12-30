import { describe, expect, it } from "vitest";
import { addedPoints, forecastTone, loadColor, scoreLevel, scorePercent, toApply, type DistributeRow } from "../assignment";
import { msDemoUrl, msErrorText, msStartUrl, normalizeJoinCode } from "../sso";

const row = (itemKey: string, userId: string | null, points: number | null = 3) =>
  ({ itemKey, title: itemKey, priority: "Medium", points, userId, name: userId ?? "", score: 0.6, reasons: [], alternatives: [], note: null }) as unknown as DistributeRow;

describe("akıllı atama yardımcıları", () => {
  it("skor yüzdesi 0–100 arasında", () => {
    expect(scorePercent(0.781)).toBe(78);
    expect(scorePercent(1.4)).toBe(100);
    expect(scorePercent(-1)).toBe(0);
  });
  it("seviye eşiğe göre", () => {
    expect(scoreLevel(0.75).label).toBe("Güçlü");
    expect(scoreLevel(0.56).label).toBe("Uygun");
    expect(scoreLevel(0.4).label).toBe("Orta");
    expect(scoreLevel(0.1).label).toBe("Zayıf");
  });
  it("yük ve tahmin renkleri", () => {
    expect(loadColor(95)).toBe("error"); expect(loadColor(75)).toBe("warning"); expect(loadColor(10)).toBe("success");
    expect(forecastTone(0.9)).toBe("success"); expect(forecastTone(0.6)).toBe("warning"); expect(forecastTone(0.1)).toBe("error");
  });
  it("dağıtım: seçim öneriyi ezer, boş seçim atlanır", () => {
    const rows = [row("A-1", "u1"), row("A-2", "u2"), row("A-3", null)];
    expect(toApply(rows, { "A-2": "u3", "A-1": "" })).toEqual([{ itemKey: "A-2", userId: "u3" }]);
    expect(addedPoints([row("A-1", "u1", 5), row("A-2", "u1", null)], {})).toEqual({ u1: 8 });
  });
});

describe("okul / kişisel Microsoft girişi", () => {
  it("katılma kodu normalleşir", () => {
    expect(normalizeJoinCode("esn 7k2q 9mxd")).toBe("ESN-7K2Q-9MXD");
    expect(normalizeJoinCode("7K2Q-9MXO")).toBe("ESN-7K2Q-9MX0");
    expect(normalizeJoinCode("ESN-123")).toBeNull();
  });
  it("başlatma adresi", () => {
    expect(msStartUrl("create", { workspace: " Grup 3 ", remember: true })).toBe("/api/auth/microsoft/start?intent=create&workspace=Grup+3&remember=true");
    expect(msStartUrl("login")).toBe("/api/auth/microsoft/start?intent=login");
  });
  it("hata metinleri", () => {
    expect(msErrorText(null)).toBe("");
    expect(msErrorText("bad_code")).toMatch(/kod/i);
    expect(msErrorText("bilinmeyen")).toMatch(/tamamlanamadı/);
  });
});

describe("deneme modu", () => {
  it("dönüş adresi", () => {
    expect(msDemoUrl("abc", "a@b.co", "Ayşe", "school")).toBe("/api/auth/microsoft/demo-callback?state=abc&email=a%40b.co&kind=school&name=Ay%C5%9Fe");
    expect(msDemoUrl("abc", "a@b.co", "", "personal")).not.toContain("name=");
  });
});
