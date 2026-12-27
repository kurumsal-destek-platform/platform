import { useState } from "react";
import { Link as RouterLink, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Alert, Box, Button, Card, CardContent, Stack, Typography } from "@mui/material";
import { api } from "../api";
import { DecideButtons } from "../components/ApprovalTimeline";
import { ErrorState, ListSkeleton } from "../components/ui";
import { FormLines } from "./ApprovalsPage";

interface ByToken { approvalId: string; ticketId: string; label: string; status: string; ticketTitle: string; requester?: string; typeName?: string; form: string[]; canDecide: boolean }

// E-postadaki "Onayla / Reddet" bağlantısı: telefonda tek ekranda karar
export default function ApprovalDecidePage() {
  const token = useSearchParams()[0].get("token") ?? "";
  const qc = useQueryClient();
  const [result, setResult] = useState<"approved" | "rejected" | null>(null);
  const q = useQuery({ queryKey: ["approvalToken", token], enabled: !!token, retry: false, queryFn: async () => (await api.get<ByToken>("/api/approvals/by-token", { params: { token } })).data });
  const decide = useMutation({
    mutationFn: async (d: { approve: boolean; note: string }) => api.post("/api/approvals/by-token", { token, ...d }),
    onSuccess: (_, d) => { setResult(d.approve ? "approved" : "rejected"); qc.invalidateQueries({ queryKey: ["approvals"] }); },
  });
  const a = q.data;
  return (
    <Box component="main" sx={{ minHeight: "100vh", display: "grid", placeItems: { xs: "start center", sm: "center" }, p: 2 }}>
      <Box sx={{ width: "100%", maxWidth: 520 }}>
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", my: 2 }}>
          <Box component="img" src="/esenn-logo.svg" alt="" width={36} height={36} />
          <Typography sx={{ fontWeight: 800, letterSpacing: 1.2, color: "primary.main" }}>ESENN</Typography>
        </Stack>
        <Card>
          <CardContent sx={{ p: 2.5 }}>
            {!token && <Alert severity="error">Bağlantı eksik. E-postadaki düğmeye yeniden dokunun.</Alert>}
            {q.isLoading && token && <ListSkeleton rows={3} />}
            {q.error && <ErrorState error={q.error} />}
            {a && (<>
              <Typography variant="body2" color="text.secondary">{a.label}</Typography>
              <Typography variant="h5" component="h1" sx={{ mt: 0.5 }}>{a.ticketTitle}</Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>{[a.requester, a.typeName].filter(Boolean).join(" · ")}</Typography>
              <FormLines lines={a.form} />
              <Box sx={{ mt: 2.5 }}>
                {result ? <Alert severity={result === "approved" ? "success" : "info"}>{result === "approved" ? "Onayladınız. Talep sıradaki adıma geçti." : "Reddettiniz. Talep sahibine gerekçenizle bildirildi."}</Alert>
                  : a.status !== "pending" ? <Alert severity="info">Bu adım için karar zaten verilmiş.</Alert>
                    : a.canDecide ? <DecideButtons big busy={decide.isPending} error={decide.error} onDecide={(approve, note) => decide.mutate({ approve, note })} />
                      : <Alert severity="warning">Bu onay başka bir kişiye ait. Doğru hesapla giriş yaptığınızdan emin olun.</Alert>}
              </Box>
            </>)}
            <Stack direction="row" spacing={1} sx={{ mt: 2 }}>
              {a && <Button component={RouterLink} to={`/tickets?open=${a.ticketId}`}>Talebi aç</Button>}
              <Button component={RouterLink} to="/approvals">Tüm onaylarım</Button>
            </Stack>
          </CardContent>
        </Card>
      </Box>
    </Box>
  );
}
