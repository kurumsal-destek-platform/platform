import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Alert, Box, Button, Stack, TextField, Typography } from "@mui/material";
import CheckIcon from "@mui/icons-material/CheckRounded";
import CloseIcon from "@mui/icons-material/CloseRounded";
import { api, errorMessage, timeAgo, type TicketApproval } from "../api";
import { ErrorState, ListSkeleton } from "./ui";
import { Wings } from "./Trail";

const STATE: Record<TicketApproval["status"], string> = { waiting: "Sırası gelmedi", pending: "Karar bekleniyor", approved: "Onayladı", rejected: "Reddetti", skipped: "Atlandı" };

// Karar düğmeleri: onay tek dokunuş, ret için gerekçe zorunlu. Liste, detay ve e-posta bağlantısı aynı bileşeni kullanır.
export function DecideButtons({ onDecide, busy, error, big }: { onDecide: (approve: boolean, note: string) => void; busy: boolean; error?: unknown; big?: boolean }) {
  const [rejecting, setRejecting] = useState(false);
  const [note, setNote] = useState("");
  return (
    <Box>
      {!!error && <Alert severity="error" sx={{ mb: 1.5 }}>{errorMessage(error)}</Alert>}
      {rejecting ? (
        <Stack component="form" spacing={1.5} onSubmit={(e) => { e.preventDefault(); if (note.trim()) onDecide(false, note.trim()); }}>
          <TextField label="Ret gerekçesi" value={note} onChange={(e) => setNote(e.target.value)} required autoFocus multiline minRows={2} helperText="Talep sahibi bu notu görür." slotProps={{ htmlInput: { maxLength: 500 } }} />
          <Stack direction="row" spacing={1}>
            <Button type="submit" color="error" variant="contained" disabled={busy || !note.trim()}>Reddet</Button>
            <Button onClick={() => setRejecting(false)}>Vazgeç</Button>
          </Stack>
        </Stack>
      ) : (
        <Stack direction="row" spacing={1}>
          <Button variant="contained" startIcon={<CheckIcon />} size={big ? "large" : "medium"} disabled={busy} onClick={() => onDecide(true, "")} sx={{ flex: big ? 1 : { xs: 1, sm: "0 0 auto" }, minHeight: 44 }}>Onayla</Button>
          <Button variant="outlined" color="error" startIcon={<CloseIcon />} size={big ? "large" : "medium"} disabled={busy} onClick={() => setRejecting(true)} sx={{ flex: big ? 1 : { xs: 1, sm: "0 0 auto" }, minHeight: 44 }}>Reddet</Button>
        </Stack>
      )}
    </Box>
  );
}

export function useDecide(ticketId: string, approvalId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (d: { approve: boolean; note: string }) => api.post(`/api/tickets/${ticketId}/approvals/${approvalId}/decide`, d),
    onSettled: () => { for (const k of ["approvals", "ticketApprovals", "allTickets", "ticket", "myTickets"]) qc.invalidateQueries({ queryKey: [k] }); },
  });
}

export default function ApprovalTimeline({ ticketId }: { ticketId: string }) {
  const q = useQuery({ queryKey: ["ticketApprovals", ticketId], queryFn: async () => (await api.get<TicketApproval[]>(`/api/tickets/${ticketId}/approvals`)).data });
  if (q.isLoading) return <ListSkeleton rows={2} />;
  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />;
  if (!q.data?.length) return null;
  return (
    <Box component="ol" aria-label="Onay adımları" sx={{ listStyle: "none", m: 0, p: 0 }}>
      {q.data.map((a, i) => <Step key={a.id} a={a} ticketId={ticketId} last={i === q.data.length - 1} />)}
    </Box>
  );
}

function Step({ a, ticketId, last }: { a: TicketApproval; ticketId: string; last: boolean }) {
  const decide = useDecide(ticketId, a.id);
  const done = a.status === "approved", bad = a.status === "rejected", now = a.status === "pending";
  const color = bad ? "error.main" : done || now ? "primary.main" : "text.disabled";
  const who = a.decidedBy ?? a.approver;
  return (
    <Box component="li" sx={{ display: "flex", gap: 1.5, position: "relative", pb: last ? 0 : 2.25,
      "&::before": last ? undefined : { content: '""', position: "absolute", left: 11, top: 26, bottom: 2, borderLeft: done ? "2px solid" : "2px dotted", borderColor: done ? "primary.main" : "text.disabled" } }}>
      <Box sx={{ width: 24, height: 24, borderRadius: "50%", border: 2, borderColor: color, flexShrink: 0, display: "grid", placeItems: "center",
        bgcolor: done ? "primary.main" : bad ? "error.main" : "background.paper", color: done ? "primary.contrastText" : bad ? "error.contrastText" : color, "& svg": { fontSize: 14 } }}>
        {done ? <CheckIcon /> : bad ? <CloseIcon /> : now ? <Wings size={13} /> : null}
      </Box>
      <Box sx={{ flex: 1, minWidth: 0 }}>
        <Typography variant="body2" sx={{ fontWeight: 700 }}>{a.label}</Typography>
        <Typography variant="body2" color="text.secondary">
          {[who, STATE[a.status], a.decidedAt && timeAgo(a.decidedAt)].filter(Boolean).join(" · ")}
        </Typography>
        {a.note && <Typography variant="body2" sx={{ mt: 0.5, pl: 1.25, borderLeft: 2, borderColor: "divider", overflowWrap: "anywhere" }}>{a.note}</Typography>}
        {now && a.canDecide && <Box sx={{ mt: 1.25 }}><DecideButtons busy={decide.isPending} error={decide.error} onDecide={(approve, note) => decide.mutate({ approve, note })} /></Box>}
      </Box>
    </Box>
  );
}
