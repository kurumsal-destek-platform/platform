import { PRIORITIES, type AskDataResult } from "./api";

// ---- "?" ile soru sorma ----
// "?" ile başlayan yazı kesin olarak sorudur; talep/SLA/kaç gibi kelimeler geçen uzunca cümle de öneri olarak sunulur.
export function parseAsk(text: string): { question: string; explicit: boolean; likely: boolean } {
  const t = text.trim();
  if (t.startsWith("?")) return { question: t.replace(/^\?+\s*/, ""), explicit: true, likely: true };
  const words = t.split(/\s+/).length;
  return { question: t, explicit: false, likely: words >= 3 && /talep|sla|kaç|göre|geçen|son \d+|ortalama|memnuniyet/i.test(t) };
}

// ---- Filtre etiketleri ----
// Sunucu cümleyi filtreye çevirir; kullanıcı etiketi değiştirince filtre yeniden Türkçe cümleye dökülüp aynı uca sorulur.
export type ChipKind = "date" | "status" | "priority" | "category" | "department" | "assignee" | "reporter" | "sla" | "unassigned" | "groupBy" | "metric";
export interface AskFilter {
  date?: string; status?: string; priority?: string; category?: string[]; department?: string[]; assignee?: string; reporter?: string;
  sla?: boolean; unassigned?: boolean; groupBy?: string; metric?: string;
}
export interface FilterChip { kind: ChipKind; label: string; value: string }

export const DATE_OPTIONS = ["Bugün", "Dün", "Bu hafta", "Geçen hafta", "Son 7 gün", "Son 30 gün", "Bu ay", "Geçen ay", "Son 90 gün", "Bu yıl", "Geçen yıl"];
export const STATUS_OPTIONS: Record<string, string> = { open: "Açık", resolved: "Çözülen", waiting: "Yanıt bekleniyor", pending: "Onay bekliyor" };
export const PRIORITY_OPTIONS: Record<string, string> = { critical: "Kritik/Yüksek", high: "Yüksek", low: "Düşük" };
export const GROUP_OPTIONS: Record<string, string> = {
  category: "Kategoriye göre", department: "Departmana göre", assignee: "Uzmana göre", priority: "Önceliğe göre", status: "Duruma göre",
  day: "Güne göre", week: "Haftaya göre", month: "Aya göre",
};
export const METRIC_OPTIONS: Record<string, string> = { count: "Talep sayısı", avg_resolution_hours: "Ortalama çözüm süresi", csat: "Memnuniyet" };

const after = (chips: string[], prefix: string) => {
  const c = chips.find((x) => x.startsWith(`${prefix}: `));
  return c?.slice(prefix.length + 2);
};

// Sunucunun cevabı → düzenlenebilir filtre
export function filterFromResult(r: Pick<AskDataResult, "chips" | "filter">): AskFilter {
  const f = r.filter;
  const st = f.statuses ?? [];
  const pr = f.priorities ?? [];
  return {
    date: f.dateLabel ?? undefined,
    status: st.includes("pending_approval") ? "pending" : st.length === 1 && st[0] === "waiting" ? "waiting" : st.includes("resolved") ? "resolved" : st.length ? "open" : undefined,
    priority: pr.includes("Critical") ? "critical" : pr.includes("High") ? "high" : pr.includes("Low") ? "low" : undefined,
    category: f.categories?.length ? f.categories : undefined,
    department: f.departments?.length ? f.departments : undefined,
    assignee: f.assigneeId ? after(r.chips, "Atanan") : undefined,
    reporter: f.reporterId ? after(r.chips, "Talep eden") : undefined,
    sla: f.slaBreached || undefined,
    unassigned: f.unassigned || undefined,
    groupBy: f.groupBy ?? undefined,
    metric: f.metric && f.metric !== "count" ? f.metric : undefined,
  };
}

export function chipsOf(f: AskFilter): FilterChip[] {
  const out: FilterChip[] = [];
  const add = (kind: ChipKind, label: string, value?: string) => { if (value) out.push({ kind, label, value }); };
  add("date", "Tarih", f.date);
  add("department", "Departman", f.department?.join(", "));
  add("category", "Kategori", f.category?.join(", "));
  add("status", "Durum", f.status && STATUS_OPTIONS[f.status]);
  add("priority", "Öncelik", f.priority && PRIORITY_OPTIONS[f.priority]);
  if (f.sla) add("sla", "SLA", "Aşıldı");
  if (f.unassigned) add("unassigned", "Atanan", "Kimse");
  add("assignee", "Atanan", f.assignee);
  add("reporter", "Talep eden", f.reporter);
  add("groupBy", "Dağılım", f.groupBy && GROUP_OPTIONS[f.groupBy]);
  add("metric", "Ölçü", f.metric && METRIC_OPTIONS[f.metric]);
  return out;
}

export const withoutChip = (f: AskFilter, kind: ChipKind): AskFilter => ({ ...f, [kind]: undefined });

// Filtre → sunucunun anladığı Türkçe cümle
export function sentenceOf(f: AskFilter): string {
  const p: string[] = [];
  if (f.date) p.push(f.date.toLocaleLowerCase("tr-TR"));
  if (f.department?.length) p.push(f.department.join(" ve ") + " departmanı");
  if (f.category?.length) p.push(f.category.map((c) => c.replace(/\//g, " ")).join(" ve ") + " kategorisi");
  if (f.assignee) p.push(`${f.assignee}'e atanan`);
  if (f.reporter) p.push(`${f.reporter}'in açtığı`);
  if (f.sla) p.push("SLA'yı aşan");
  if (f.unassigned) p.push("atanmamış");
  if (f.priority) p.push({ critical: "kritik", high: "yüksek öncelikli", low: "düşük öncelikli" }[f.priority] ?? "");
  if (f.status) p.push({ open: "açık", resolved: "çözülen", waiting: "yanıt bekleyen", pending: "onay bekleyen" }[f.status] ?? "");
  p.push("talepler");
  if (f.groupBy) p.push({ category: "kategoriye göre", department: "departmana göre", assignee: "kişiye göre", priority: "önceliğe göre", status: "duruma göre", day: "güne göre", week: "haftaya göre", month: "aya göre" }[f.groupBy] ?? "");
  if (f.metric) p.push({ avg_resolution_hours: "ortalama çözüm süresi", csat: "ortalama memnuniyet" }[f.metric] ?? "");
  const s = p.filter(Boolean).join(" ");
  return s === "talepler" ? "tüm talepler" : s;
}

export const isEmptyFilter = (f: AskFilter) => chipsOf(f).length === 0;
export const priorityLabel = (p: string) => PRIORITIES[p] ?? p;
