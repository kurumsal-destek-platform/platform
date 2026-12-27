import { describe, expect, it } from "vitest";
import { chipsOf, filterFromResult, isEmptyFilter, parseAsk, sentenceOf, withoutChip } from "../askdata";
import type { AskDataResult } from "../api";

const result = (filter: Partial<AskDataResult["filter"]>, chips: string[] = []) => ({ chips, filter: filter as AskDataResult["filter"] });

describe("cümleyle arama", () => {
  it("'?' ile başlayan yazı sorudur, kısa kelime değildir", () => {
    expect(parseAsk("? geçen ay talepler")).toEqual({ question: "geçen ay talepler", explicit: true, likely: true });
    expect(parseAsk("vpn").likely).toBe(false);
    expect(parseAsk("geçen ay kaç talep geldi").likely).toBe(true);
  });
  it("sunucu filtresi etiketlere çevrilir", () => {
    const f = filterFromResult(result({ dateLabel: "Geçen ay", departments: ["Muhasebe"], slaBreached: true, metric: "count" }));
    expect(chipsOf(f).map((c) => `${c.label}: ${c.value}`)).toEqual(["Tarih: Geçen ay", "Departman: Muhasebe", "SLA: Aşıldı"]);
  });
  it("etiket kaldırılınca cümle de değişir", () => {
    const f = filterFromResult(result({ dateLabel: "Geçen ay", departments: ["Muhasebe"], slaBreached: true }));
    expect(sentenceOf(f)).toBe("geçen ay Muhasebe departmanı SLA'yı aşan talepler");
    expect(sentenceOf(withoutChip(f, "department"))).toBe("geçen ay SLA'yı aşan talepler");
    expect(isEmptyFilter(withoutChip(withoutChip(withoutChip(f, "department"), "sla"), "date"))).toBe(true);
    expect(sentenceOf({})).toBe("tüm talepler");
  });
  it("kişi adı etiketten okunur", () => {
    expect(filterFromResult(result({ assigneeId: "1" }, ["Atanan: Ali Kaya"])).assignee).toBe("Ali Kaya");
  });
});
