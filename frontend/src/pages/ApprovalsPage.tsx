import { useState } from "react";
import { Link as RouterLink } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Alert, Box, Button, Card, CardContent, Chip, Snackbar, Stack, Tab, Tabs, Typography } from "@mui/material";
import ApprovalIcon from "@mui/icons-material/FactCheckOutlined";
import { api, timeAgo, type MyApproval } from "../api";
import { usePendingApprovals } from "../components/Layout";
import { DecideButtons, useDecide } from "../components/ApprovalTimeline";
import { EmptyState, ErrorState, ListSkeleton, PageHeader } from "../components/ui";

export default function ApprovalsPage() {
  const [tab, setTab] = useState<"pending" | "decided">("pending");
  const [done, setDone] = useState("");
  const pending = usePendingApprovals();
  const decided = useQuery({
    queryKey: ["approvals", "decided"], enabled: tab === "decided",
    queryFn: async () => (await api.get<MyApproval[]>("/api/approvals/mine", { params: { status: "decided" } })).data,
  });
  const q = tab === "pending" ? pending : decided;
  return (
    <Box sx={{ maxWidth: 820 }}>
      <PageHeader title="Onaylarım" description="Kararınızı bekleyen talepler. Onayladığınız an talep sıradaki adıma geçer." />
      <Tabs value={tab} onChange={(_, v) => setTab(v)} sx={{ mb: 2.5, borderBottom: 1, borderColor: "divider" }}>
        <Tab value="pending" label={`Bekleyen${pending.data?.length ? ` (${pending.data.length})` : ""}`} />
        <Tab value="decided" label="Karar verdiklerim" />
      </Tabs>
      {q.isLoading && <ListSkeleton rows={3} height={150} />}
      <ErrorState error={q.error} onRetry={() => q.refetch()} />
      {q.data?.length === 0 && (tab === "pending"
        ? <EmptyState icon={<ApprovalIcon />} title="Bekleyen onayınız yok" body="Yeni bir talep onayınıza düşünce bildirim ve e-posta alırsınız." />
        : <EmptyState title="Henüz karar vermediniz" />)}
      <Stack component="ul" spacing={1.5} sx={{ m: 0, p: 0, listStyle: "none" }}>
        {q.data?.map((a) => <ApprovalCard key={a.id} a={a} onDone={setDone} />)}
      </Stack>
      <Snackbar open={!!done} autoHideDuration={4000} onClose={() => setDone("")}><Alert severity="success" variant="filled" onClose={() => setDone("")}>{done}</Alert></Snackbar>
    </Box>
  );
}

function ApprovalCard({ a, onDone }: { a: MyApproval; onDone: (m: string) => void }) {
  const decide = useDecide(a.ticketId, a.id);
  return (
    <Card component="li">
      <CardContent>
        <Stack direction="row" sx={{ gap: 1, alignItems: "flex-start", flexWrap: "wrap" }}>
          <Box sx={{ flex: "1 1 240px", minWidth: 0 }}>
            <Typography component="h2" variant="subtitle1" sx={{ overflowWrap: "anywhere" }}>{a.ticketTitle}</Typography>
            <Typography variant="body2" color="text.secondary">{[a.requester, a.typeName, timeAgo(a.createdAt)].filter(Boolean).join(" · ")}</Typography>
          </Box>
          {a.status === "pending" ? <Chip size="small" variant="outlined" label={a.label} />
            : <Chip size="small" color={a.status === "approved" ? "success" : "error"} label={a.status === "approved" ? "Onayladınız" : "Reddettiniz"} />}
        </Stack>
        <FormLines lines={a.form} />
        {a.note && <Typography variant="body2" sx={{ mt: 1 }}>Notunuz: {a.note}</Typography>}
        <Stack direction="row" sx={{ mt: 2, gap: 1, flexWrap: "wrap", alignItems: "flex-end" }}>
          {a.status === "pending" && (
            <Box sx={{ flex: "1 1 260px" }}>
              <DecideButtons busy={decide.isPending} error={decide.error}
                onDecide={(approve, note) => decide.mutate({ approve, note }, { onSuccess: () => onDone(approve ? `“${a.ticketTitle}” onaylandı.` : `“${a.ticketTitle}” reddedildi.`) })} />
            </Box>
          )}
          <Button component={RouterLink} to={`/tickets?open=${a.ticketId}`}>Talebi aç</Button>
        </Stack>
      </CardContent>
    </Card>
  );
}

// "Etiket: değer" satırları iki sütunda okunur
export function FormLines({ lines }: { lines: string[] }) {
  if (!lines?.length) return null;
  return (
    <Box component="dl" sx={{ m: 0, mt: 1.5, p: 1.5, borderRadius: 2, bgcolor: "action.hover", display: "grid", gridTemplateColumns: { xs: "1fr", sm: "minmax(120px, max-content) 1fr" }, columnGap: 2, rowGap: { xs: 0, sm: 0.5 } }}>
      {lines.map((l, i) => {
        const at = l.indexOf(": ");
        return [
          <Typography key={`k${i}`} component="dt" variant="body2" color="text.secondary">{at > 0 ? l.slice(0, at) : "Bilgi"}</Typography>,
          <Typography key={`v${i}`} component="dd" variant="body2" sx={{ m: 0, mb: { xs: 0.75, sm: 0 }, fontWeight: 600, overflowWrap: "anywhere" }}>{at > 0 ? l.slice(at + 2) : l}</Typography>,
        ];
      })}
    </Box>
  );
}
