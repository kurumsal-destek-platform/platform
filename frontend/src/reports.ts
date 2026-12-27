import type { ReportColType, ReportT } from "./api";

export const isoDay = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;

export const RANGES: { key: string; label: string; of: (now: Date) => [Date, Date] }[] = [
  { key: "30", label: "Son 30 gün", of: (n) => [new Date(n.getFullYear(), n.getMonth(), n.getDate() - 29), n] },
  { key: "ay", label: "Bu ay", of: (n) => [new Date(n.getFullYear(), n.getMonth(), 1), n] },
  { key: "gecen", label: "Geçen ay", of: (n) => [new Date(n.getFullYear(), n.getMonth() - 1, 1), new Date(n.getFullYear(), n.getMonth(), 0)] },
  { key: "90", label: "Son 90 gün", of: (n) => [new Date(n.getFullYear(), n.getMonth(), n.getDate() - 89), n] },
  { key: "yil", label: "Bu yıl", of: (n) => [new Date(n.getFullYear(), 0, 1), n] },
];
export const rangeOf = (key: string, now = new Date()): [string, string] => {
  const [a, b] = (RANGES.find((r) => r.key === key) ?? RANGES[0]).of(now);
  return [isoDay(a), isoDay(b)];
};

export function formatCell(v: string | number | null, type: ReportColType): string {
  if (v === null || v === undefined || v === "") return "—";
  if (type === "percent") return `%${(Number(v) * 100).toLocaleString("tr-TR", { maximumFractionDigits: 1 })}`;
  if (type === "integer" || type === "number") return Number(v).toLocaleString("tr-TR", { maximumFractionDigits: 2 });
  if (type === "date") return new Date(v).toLocaleDateString("tr-TR", { day: "numeric", month: "short" });
  if (type === "datetime") return new Date(v).toLocaleString("tr-TR", { dateStyle: "short", timeStyle: "short" });
  return String(v);
}
export const isNumeric = (t: ReportColType) => t === "integer" || t === "number" || t === "percent";

// Grafiğe girebilecek sütunlar: ilk sütun ad, sayısal olanlar ölçü
export const measures = (r: ReportT) => r.columns.map((c, i) => ({ ...c, i })).filter((c) => c.i > 0 && isNumeric(c.type));
