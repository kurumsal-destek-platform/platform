import { useEffect, useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import type { HubConnection } from "@microsoft/signalr";
import { api, refreshSession } from "./api";

// Sunucudan "şu adres değişti" sinyali gelince sadece ilgili ekran verileri yenilenir.
// Düzenleme formlarını besleyen sorgular (ör. tek makale, ayarlar) bilerek listede yok: yazdığınız kaybolmasın.
const MAP: [RegExp, string[]][] = [
  [/^\/api\/tickets/, ["myTickets", "allTickets", "quality", "savings", "assignSuggest", "incidentSuggestions", "knowledgeGaps", "dashboard", "approvals", "ticketApprovals", "problemCandidates", "slaRisk"]],
  [/^\/api\/approvals/, ["approvals", "ticketApprovals", "myTickets", "allTickets"]],
  [/^\/api\/request-types/, ["requestTypes"]],
  [/^\/api\/incidents/, ["incidents", "incidentSuggestions", "myTickets", "allTickets"]],
  [/^\/api\/(items|projects|sprints|links|filters|attachments)/, ["items", "myItems", "project", "projects", "sprints", "sprintRisk", "item", "links", "comments", "activity", "labels", "filters", "dashboard"]],
  [/^\/api\/problems/, ["problems", "problemCandidates"]],
  [/^\/api\/kb/, ["articles", "knowledgeGaps", "savings"]],
  [/^\/api\/users/, ["users"]],
  [/^\/api\/insights/, ["knowledgeGaps", "articles"]],
];

export type LiveState = "connecting" | "live" | "offline";

export function useLiveUpdates(userId?: string): LiveState {
  const qc = useQueryClient();
  const [state, setState] = useState<LiveState>("connecting");
  const pending = useRef(new Set<string>());
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);

  useEffect(() => {
    if (!userId) return;
    const base = (api.defaults.baseURL ?? "").replace(/\/$/, "");
    let conn: HubConnection | null = null;
    let stopped = false;
    let retry: ReturnType<typeof setTimeout> | undefined;
    const onChanged = (e: { path: string; by?: string }) => {
      const keys = new Set<string>(["notifications"]);
      if (e.by !== userId) for (const [re, ks] of MAP) if (re.test(e.path)) ks.forEach((k) => keys.add(k));
      keys.forEach((k) => pending.current.add(k));
      // Art arda gelen sinyalleri 400 ms'de bir topla
      clearTimeout(timer.current);
      timer.current = setTimeout(() => {
        const ks = new Set(pending.current);
        pending.current.clear();
        qc.invalidateQueries({ predicate: (q) => ks.has(String(q.queryKey[0])) });
      }, 400);
    };
    // SignalR ayrı parçadır: ilk ekranı bekletmesin. Kimlik HttpOnly çerezle gider.
    import("@microsoft/signalr").then(async ({ HubConnectionBuilder, LogLevel }) => {
      if (stopped) return;
      conn = new HubConnectionBuilder()
        .withUrl(`${base}/hubs/live`, { withCredentials: true })
        .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
        .configureLogging(LogLevel.None)
        .build();
      conn.on("changed", onChanged);
      conn.onreconnecting(() => setState("connecting"));
      conn.onreconnected(() => { setState("live"); qc.invalidateQueries(); });
      // Bağlantı koparsa (ör. erişim çerezi bittiyse) oturum yenilenip aralıklarla yeniden denenir
      const start = async (attempt = 0): Promise<void> => {
        if (stopped) return;
        try {
          await conn!.start();
          if (stopped) conn!.stop(); else setState("live");
        } catch {
          setState("offline");
          retry = setTimeout(async () => { if (await refreshSession()) start(attempt + 1); }, Math.min(60000, 5000 * 2 ** attempt));
        }
      };
      conn.onclose(() => { if (!stopped) { setState("connecting"); start(); } });
      await start();
    }).catch(() => { if (!stopped) setState("offline"); });
    return () => { stopped = true; clearTimeout(timer.current); clearTimeout(retry); conn?.stop().catch(() => {}); };
  }, [userId, qc]);

  return state;
}
