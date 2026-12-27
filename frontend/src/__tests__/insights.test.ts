import { describe, expect, it } from "vitest";
import { formatMetric, groupLabel, problemDescription, trendText, type ProblemSuggestion } from "../api";

describe("Cümleyle arama: sonuç biçimi", () => {
  it("ölçü birimiyle yazılır", () => {
    expect(formatMetric("avg_resolution_hours", 6.4)).toBe("6,4 sa");
    expect(formatMetric("csat", 4.31)).toBe("4,31 / 5");
    expect(formatMetric("count", 1240)).toBe("1.240");
    expect(formatMetric("csat", null)).toBe("—");
  });
  it("grup adları Türkçe gösterilir", () => {
    expect(groupLabel("priority", "Critical")).toBe("Kritik");
    expect(groupLabel("month", "2026-12")).toBe("Aralık 2026");
    expect(groupLabel("day", "2026-12-22")).toBe("22 Ara");
    expect(groupLabel("department", "Muhasebe")).toBe("Muhasebe");
  });
});

describe("Tekrarlayan sorunlar", () => {
  const s: ProblemSuggestion = {
    suggestion: { rootCause: null, workaround: "Adresi düzeltin.", sources: [{ type: "ticket", id: "1", title: "Çözüm notu", count: 3 }] },
    message: null, mode: "model", articleGap: null,
  };
  it("yapay zekâ önerisi kayda doğrulanmadı notuyla geçer", () => {
    const d = problemDescription({ count: 12, people: 7 }, s);
    expect(d).toContain("12 talep, 7 kişi");
    expect(d).toContain("doğrulanmadı");
    expect(d).not.toContain("kök neden");
  });
  it("öneri istenmediyse sadece istatistik yazılır", () => {
    expect(problemDescription({ count: 4, people: 3 })).toBe("Tekrarlayan sorun: 4 talep, 3 kişi.");
  });
  it("eğilim", () => {
    expect(trendText({ thisWeek: 5, lastWeek: 2, trend: "up" })).toBe("bu hafta 5 ↑ (geçen hafta 2)");
    expect(trendText({ thisWeek: 2, lastWeek: 2, trend: "flat" })).toContain("değişmedi");
  });
});
