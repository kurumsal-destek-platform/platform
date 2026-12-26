import type { Ticket } from "./api";

// Talebin yolculuğu: ekranın her yerinde aynı duraklar kullanılır (liste, ana sayfa, detay)
export type StageState = "done" | "current" | "todo" | "failed";
export interface Stage { label: string; state: StageState }

type StageInput = Pick<Ticket, "status" | "assigneeId" | "approvalStatus">;

export function ticketStages(t: StageInput): Stage[] {
  const hadApproval = !!t.approvalStatus || t.status === "pending_approval";
  if (t.approvalStatus === "rejected")
    return [{ label: "Açıldı", state: "done" }, { label: "Onaylanmadı", state: "failed" }];
  if (t.status === "pending_approval")
    return [{ label: "Açıldı", state: "done" }, { label: "Onayda", state: "current" }, { label: "Destekte", state: "todo" }, { label: "Çözüldü", state: "todo" }];
  const done = t.status === "resolved" || t.status === "closed";
  const working = t.status === "in_progress" || t.status === "waiting";
  const assigned = !!t.assigneeId || t.status === "assigned" || working;
  return [
    { label: "Açıldı", state: done || assigned || hadApproval ? "done" : "current" },
    ...(hadApproval ? [{ label: "Onaylandı", state: done || assigned ? "done" as const : "current" as const }] : []),
    { label: "Atandı", state: done || working ? "done" : assigned ? "current" : "todo" },
    { label: t.status === "waiting" ? "Yanıt bekliyor" : "İşlemde", state: done ? "done" : working ? "current" : "todo" },
    { label: t.status === "closed" ? "Kapandı" : "Çözüldü", state: done ? "done" : "todo" },
  ];
}

export const currentStage = (t: StageInput) => {
  const s = ticketStages(t);
  return s.find((x) => x.state === "current" || x.state === "failed") ?? s[s.length - 1];
};

export const isTicketOpen = (status: string) => ["open", "assigned", "in_progress", "waiting"].includes(status);
export const ticketLink = (id: string, support: boolean) => `/tickets?${support ? "tab=all&" : ""}open=${id}`;
