// Akıllı görev atama ve sprint planlama: tipler ve saf yardımcılar (docs/AKILLI-ATAMA.md)

export type AssignmentMode = "off" | "suggest" | "auto";

export interface AssignCandidate {
  userId: string; name: string; score: number;
  parts: { experience: number; expertise: number; load: number; velocity: number };
  openPoints: number; capacity: number; reasons: string[];
}
export interface AssignSuggestions {
  mode: AssignmentMode; source?: "rag" | "kelime" | "yok"; decisive?: boolean; explanation: string;
  autoRule?: { minScore: number; minMargin: number };
  candidates: AssignCandidate[];
  eliminated: { userId: string; name: string; reason: string }[];
}
export interface AssignmentHistoryRow {
  id: string; mode: string; outcome: "pending" | "accepted" | "overridden" | "auto" | "undone";
  createdAt: string; resolvedAt?: string | null; changedLater: boolean; score?: number | null; runnerUpScore?: number | null;
  recommended?: string | null; finalAssignee?: string | null; decidedBy?: string | null; reasons?: string[] | null;
}
export interface Absence { id: string; from: string; to: string; reason: string }
export interface TeamMember {
  userId: string; name: string; weeklyCapacity: number; capacity: number; openPoints: number; loadPercent: number;
  onLeave: boolean; pointsPerWeek: number; expertise: string[]; absences: (Absence & { userId: string })[];
}
export interface TeamLoad { key: string; assignmentMode: AssignmentMode; sprintWeeks: number; members: TeamMember[] }
export interface AssignmentStats {
  total: number; pending: number; accepted: number; overridden: number; auto: number; undone: number; changedLater: number;
  acceptanceRate: number | null; autoKeptRate: number | null;
}
export interface DistributeRow {
  itemKey: string; title: string; priority: string; points?: number | null;
  userId?: string | null; name?: string | null; score?: number | null; reasons: string[];
  alternatives: { userId: string; name: string; score: number }[]; note?: string | null;
}
export interface DistributePreview { sprintId: string; items: DistributeRow[]; addedLoad: { userId: string; points: number }[]; unassignable: number }
export interface SprintForecast {
  available: boolean; message: string; probability?: number; label?: string;
  remainingPoints?: number; daysLeft?: number; p50Date?: string | null; p85Date?: string | null;
  historyDays?: number; meanPointsPerDay?: number; simulations?: number; method?: string;
}

export const MODES: { key: AssignmentMode; label: string; help: string }[] = [
  { key: "off", label: "Kapalı", help: "Sistem öneri yapmaz." },
  { key: "suggest", label: "Öner", help: "İş penceresinde en uygun kişiler önerilir; atamayı yönetici yapar." },
  { key: "auto", label: "Otomatik ata", help: "Karar netse yeni iş kendiliğinden atanır; değilse öneri olarak kalır. Her zaman geri alınabilir." },
];
export const modeLabel = (m?: string) => MODES.find((x) => x.key === m)?.label ?? "Öner";

// Puan mutlaktır (0–1): adayların birbirine göre "uyum yüzdesi" değil. Zayıf bir lider de zayıf görünür.
export const scorePercent = (s: number) => Math.round(Math.max(0, Math.min(1, s)) * 100);
export function scoreLevel(s: number, minScore = 0.55): { label: string; color: "success" | "warning" | "default" } {
  if (s >= minScore + 0.15) return { label: "Güçlü", color: "success" };
  if (s >= minScore) return { label: "Uygun", color: "success" };
  if (s >= minScore - 0.2) return { label: "Orta", color: "warning" };
  return { label: "Zayıf", color: "default" };
}

export const PART_LABELS: [keyof AssignCandidate["parts"], string, number][] = [
  ["experience", "Benzer iş", 0.4], ["expertise", "Uzmanlık", 0.25], ["load", "Uygunluk (yük)", 0.2], ["velocity", "Hız", 0.15],
];

export function loadColor(pct: number): "success" | "warning" | "error" {
  return pct >= 90 ? "error" : pct >= 70 ? "warning" : "success";
}

export const SOURCE_LABEL: Record<string, string> = {
  rag: "anlam benzerliği (yapay zekâ)", kelime: "kelime benzerliği", yok: "geçmiş iş yok",
};

export function forecastTone(p?: number): "success" | "warning" | "error" {
  if (p == null) return "warning";
  return p >= 0.8 ? "success" : p >= 0.5 ? "warning" : "error";
}

export const OUTCOME_LABEL: Record<AssignmentHistoryRow["outcome"], string> = {
  pending: "Öneri bekliyor", accepted: "Öneri kabul edildi", overridden: "Başka biri atandı", auto: "Otomatik atandı", undone: "Otomatik atama geri alındı",
};

// Sprint dağıtım önizlemesi: yöneticinin seçimleri uygulanacak listeye çevrilir (boş seçim = atanmaz)
export function toApply(rows: DistributeRow[], picks: Record<string, string>): { itemKey: string; userId: string | null }[] {
  return rows.map((r) => {
    const pick = r.itemKey in picks ? picks[r.itemKey] : r.userId ?? "";
    return { itemKey: r.itemKey, userId: pick || null };
  }).filter((x) => x.userId !== null);
}

// Her kişiye dağıtımla eklenecek puan (önizlemede yük çubuğu için)
export function addedPoints(rows: DistributeRow[], picks: Record<string, string>): Record<string, number> {
  const out: Record<string, number> = {};
  for (const r of rows) {
    const who = r.itemKey in picks ? picks[r.itemKey] : r.userId ?? "";
    if (who) out[who] = (out[who] ?? 0) + (r.points ?? 3);
  }
  return out;
}

export const fmtDay = (iso?: string | null) =>
  iso ? new Date(iso).toLocaleDateString("tr-TR", { day: "numeric", month: "short" }) : "—";

// "2026-12-29" biçimi (izin formu için yerel gün)
export const todayIso = (d = new Date()) => {
  const z = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${z(d.getMonth() + 1)}-${z(d.getDate())}`;
};
