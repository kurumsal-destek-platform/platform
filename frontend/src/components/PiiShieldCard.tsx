import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Box, Button, Card, CardContent, Chip, Dialog, DialogActions, DialogContent, DialogTitle, LinearProgress, Stack, Typography,
} from "@mui/material";
import ShieldIcon from "@mui/icons-material/ShieldOutlined";
import { api, errorMessage, timeAgo } from "../api";

interface TypeCount { type: string; label: string; count: number }
interface Report { days: number; events: number; total: number; byType: TypeCount[]; recent: { action: string; userName: string; source: string; at: string }[] }
interface ScanResult { dryRun: boolean; records: number; total: number; byType: TypeCount[] }

// Ayarlar > KVKK veri kalkanı: son 30 günde gizlenen hassas veriler + geçmiş kayıt taraması (Admin)
export default function PiiShieldCard({ isAdmin }: { isAdmin: boolean }) {
  const qc = useQueryClient();
  const [scan, setScan] = useState<ScanResult | null>(null);
  const report = useQuery({ queryKey: ["piiReport"], queryFn: async () => (await api.get<Report>("/api/privacy/shield/report")).data });
  const run = useMutation({
    mutationFn: async (dryRun: boolean) => (await api.post<ScanResult>("/api/privacy/shield/scan", null, { params: { dryRun } })).data,
    onSuccess: (r) => { setScan(r); if (!r.dryRun) qc.invalidateQueries({ queryKey: ["piiReport"] }); },
  });
  const r = report.data;

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 0.5 }}>
          <ShieldIcon color="primary" />
          <Typography variant="subtitle1" sx={{ fontWeight: 700, flex: 1 }}>KVKK veri kalkanı</Typography>
          <Chip size="small" color="success" label="Açık" />
        </Stack>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 1.5 }}>
          Talep, mesaj, iş kaydı, makale, e-posta ve asistan sorularındaki TC kimlik no, kart, IBAN ve şifreler kaydedilmeden gizlenir.
          Yapay zekâya ve dışa aktarmaya da gitmez. Aşağıdaki sayılar sadece türü gösterir; değerlerin kendisi hiçbir yerde tutulmaz.
        </Typography>
        {report.isLoading && <LinearProgress />}
        {report.error && <Alert severity="error">{errorMessage(report.error)}</Alert>}
        {r && (
          <>
            <Box sx={{ display: "grid", gap: 1, gridTemplateColumns: { xs: "repeat(2, 1fr)", sm: "repeat(4, 1fr)" }, mb: 1.5 }}>
              {r.byType.map((t) => (
                <Box key={t.type} sx={{ p: 1.25, borderRadius: 2, bgcolor: "action.hover" }}>
                  <Typography variant="h6" sx={{ fontWeight: 800, lineHeight: 1.2 }}>{t.count}</Typography>
                  <Typography variant="caption" color="text.secondary">{t.label}</Typography>
                </Box>
              ))}
            </Box>
            <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 1 }}>
              Son {r.days} günde {r.total} hassas veri gizlendi{r.total ? ` (${r.events} kayıtta)` : ""}.
            </Typography>
            {r.recent.slice(0, 5).map((x, i) => (
              <Typography key={i} variant="body2" sx={{ py: 0.25 }}>
                <b>{x.action}</b> · {x.source} · {x.userName} · <Typography component="span" variant="caption" color="text.secondary">{timeAgo(x.at)}</Typography>
              </Typography>
            ))}
          </>
        )}
        {isAdmin && (
          <Stack direction="row" spacing={1} sx={{ mt: 1.5 }}>
            <Button variant="outlined" onClick={() => run.mutate(true)} disabled={run.isPending}>
              {run.isPending ? "Taranıyor…" : "Geçmiş kayıtları tara"}
            </Button>
          </Stack>
        )}
        {run.error && <Alert severity="error" sx={{ mt: 1 }}>{errorMessage(run.error)}</Alert>}
      </CardContent>

      <Dialog open={!!scan} onClose={() => setScan(null)} fullWidth maxWidth="sm">
        <DialogTitle>{scan?.dryRun ? "Tarama sonucu" : "Gizleme tamamlandı"}</DialogTitle>
        <DialogContent>
          {scan && scan.total === 0 && <Alert severity="success">Kayıtlı verilerde hassas bilgi bulunmadı.</Alert>}
          {scan && scan.total > 0 && (
            <>
              <Typography sx={{ mb: 1 }}>
                {scan.records} kayıtta {scan.total} hassas veri {scan.dryRun ? "bulundu" : "gizlendi"}:
              </Typography>
              <Stack direction="row" spacing={1} sx={{ flexWrap: "wrap", rowGap: 1, mb: 1.5 }}>
                {scan.byType.map((t) => <Chip key={t.type} label={`${t.label}: ${t.count}`} />)}
              </Stack>
              {scan.dryRun && (
                <Alert severity="warning">Gizleme geri alınamaz. Değerlerin son haneleri görünür kalır, gerisi kalıcı olarak silinir.</Alert>
              )}
            </>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setScan(null)}>Kapat</Button>
          {scan?.dryRun && scan.total > 0 && (
            <Button variant="contained" color="warning" disabled={run.isPending} onClick={() => run.mutate(false)}>Hepsini gizle</Button>
          )}
        </DialogActions>
      </Dialog>
    </Card>
  );
}
