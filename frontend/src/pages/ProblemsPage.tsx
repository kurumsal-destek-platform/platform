import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Box, Button, Card, CardContent, Chip, CircularProgress, Dialog, DialogActions, DialogContent, DialogTitle,
  FormControlLabel, LinearProgress, Link, MenuItem, Snackbar, Stack, Switch, TextField, Typography,
} from "@mui/material";
import RepeatIcon from "@mui/icons-material/RepeatOutlined";
import AutoIcon from "@mui/icons-material/AutoAwesome";
import {
  api, errorMessage, problemDescription, timeAgo, TICKET_STATUSES, trendText,
  type ProblemCandidate, type ProblemSuggestion, type ProblemT,
} from "../api";

const STATUS: Record<string, { label: string; color: "warning" | "info" | "success" | "default" }> = {
  analysis: { label: "Analiz", color: "warning" }, known_error: { label: "Bilinen hata", color: "info" },
  resolved: { label: "Çözüldü", color: "success" }, closed: { label: "Kapandı", color: "default" },
};

// Tekrarlayan sorunlar: aynı sorunu tekrar tekrar çözmek yerine kök nedeni bulmak
export default function ProblemsPage() {
  const qc = useQueryClient();
  const [days, setDays] = useState(30);
  const [open, setOpen] = useState<string | null>(null);
  const [toast, setToast] = useState("");

  const candidates = useQuery({
    queryKey: ["problemCandidates", days],
    queryFn: async () => (await api.get<ProblemCandidate[]>("/api/problems/candidates", { params: { days } })).data,
  });
  const problems = useQuery({
    queryKey: ["problems"],
    queryFn: async () => (await api.get<ProblemT[]>("/api/problems")).data,
  });
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ["problemCandidates"] });
    qc.invalidateQueries({ queryKey: ["problems"] });
  };

  return (
    <Box>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
        <RepeatIcon color="primary" />
        <Typography variant="h5" sx={{ fontWeight: 700, flex: 1 }}>Tekrarlayan sorunlar</Typography>
        <TextField select size="small" label="Dönem" value={days} onChange={(e) => setDays(Number(e.target.value))} sx={{ minWidth: 130 }}>
          {[7, 30, 60, 90, 180].map((d) => <MenuItem key={d} value={d}>Son {d} gün</MenuItem>)}
        </TextField>
      </Stack>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 3 }}>
        Farklı kişilerden gelen, aynı sorunu anlatan talepler burada toplanır. Problem kaydı açıp kök nedeni bir kez çözün.
      </Typography>

      {candidates.isLoading && <LinearProgress sx={{ mb: 2 }} />}
      {candidates.error && <Alert severity="error" sx={{ mb: 2 }}>{errorMessage(candidates.error)}</Alert>}
      {candidates.data?.length === 0 && <Alert severity="success" sx={{ mb: 3 }}>Bu dönemde tekrarlayan bir sorun görünmüyor.</Alert>}
      {candidates.data?.[0]?.mode === "keyword" && (
        <Alert severity="info" sx={{ mb: 2 }}>Yapay zekâ servisi şu an kullanılamıyor; gruplar kelime benzerliğiyle bulundu.</Alert>
      )}
      <Stack spacing={2} sx={{ mb: 4 }}>
        {candidates.data?.map((c) => (
          <CandidateCard key={c.ticketIds[0]} c={c} onCreated={(p) => { refresh(); setToast(`${p.key} açıldı`); setOpen(p.id); }} />
        ))}
      </Stack>

      <Typography variant="h6" sx={{ fontWeight: 700, mb: 1 }}>Problem kayıtları</Typography>
      {problems.error && <Alert severity="error">{errorMessage(problems.error)}</Alert>}
      {problems.data?.length === 0 && <Typography variant="body2" color="text.secondary">Henüz problem kaydı yok.</Typography>}
      <Stack spacing={1}>
        {problems.data?.map((p) => (
          <Card key={p.id} variant="outlined">
            <CardContent sx={{ py: 1.5, "&:last-child": { pb: 1.5 } }}>
              <Stack direction="row" spacing={1.5} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
                <Typography variant="body2" sx={{ fontWeight: 700 }}>{p.key}</Typography>
                <Typography variant="body2" sx={{ flex: 1, minWidth: 160 }}>{p.title}</Typography>
                <Chip size="small" color={STATUS[p.status]?.color ?? "default"} label={STATUS[p.status]?.label ?? p.status} />
                <Typography variant="caption" color="text.secondary">{p.ticketCount} talep · {p.people} kişi · {p.openTicketCount} açık</Typography>
                <Button size="small" onClick={() => setOpen(p.id)}>Aç</Button>
              </Stack>
            </CardContent>
          </Card>
        ))}
      </Stack>

      {open && <ProblemDialog key={open} id={open} onClose={() => setOpen(null)} onChanged={(m) => { refresh(); setToast(m); }} />}
      <Snackbar open={!!toast} autoHideDuration={4000} onClose={() => setToast("")} message={toast} />
    </Box>
  );
}

function CandidateCard({ c, onCreated }: { c: ProblemCandidate; onCreated: (p: ProblemT) => void }) {
  const nav = useNavigate();
  const qc = useQueryClient();
  const suggest = useMutation({
    mutationFn: async () => (await api.post<ProblemSuggestion>("/api/problems/suggestion",
      { ticketIds: c.ticketIds, title: c.title }, { timeout: 90000 })).data,
  });
  const create = useMutation({
    mutationFn: async () => (await api.post<ProblemT>("/api/problems",
      { title: c.title, description: problemDescription(c, suggest.data), ticketIds: c.ticketIds, fromRecurring: true })).data,
    onSuccess: onCreated,
  });
  const draft = useMutation({
    mutationFn: async () => (await api.post<{ id: string; aiGenerated: boolean }>("/api/insights/knowledge-gaps/draft",
      { topic: suggest.data!.articleGap!.topic, questionIds: [], ticketIds: suggest.data!.articleGap!.ticketIds }, { timeout: 120000 })).data,
    onSuccess: (r) => { qc.invalidateQueries({ queryKey: ["articles"] }); nav(`/kb?article=${r.id}${r.aiGenerated ? "&ai=1" : ""}`); },
  });
  const s = suggest.data;
  const error = suggest.error ?? create.error ?? draft.error;

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack direction={{ xs: "column", md: "row" }} spacing={2}>
          <Box sx={{ flex: 1, minWidth: 0 }}>
            <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>{c.title}</Typography>
            <Stack direction="row" spacing={1} sx={{ my: 1, flexWrap: "wrap", rowGap: 0.5 }}>
              <Chip size="small" color="primary" label={`${c.count} talep`} />
              <Chip size="small" variant="outlined" label={`${c.people} kişi`} />
              <Chip size="small" variant="outlined" color={c.trend === "up" ? "error" : c.trend === "down" ? "success" : "default"} label={trendText(c)} />
              {c.avgResolutionHours != null && <Chip size="small" variant="outlined" label={`ort. çözüm ${c.avgResolutionHours.toLocaleString("tr-TR")} sa`} />}
              <Chip size="small" variant="outlined" label={`son: ${timeAgo(c.last)}`} />
            </Stack>
            <Typography variant="body2" color="text.secondary">{c.category}{c.departments.length > 0 && ` · ${c.departments.join(", ")}`}</Typography>
            <Stack sx={{ mt: 1 }} spacing={0.25}>
              {c.sample.slice(0, 3).map((t) => t && (
                <Link key={t.id} component="button" variant="body2" underline="hover" sx={{ textAlign: "left" }}
                  onClick={() => nav(`/tickets?tab=all&open=${t.id}`)}>{t.title}</Link>
              ))}
            </Stack>
          </Box>
          <Stack spacing={1} sx={{ justifyContent: "center", minWidth: 200 }}>
            <Button variant="outlined" disabled={suggest.isPending} onClick={() => suggest.mutate()}
              startIcon={suggest.isPending ? <CircularProgress size={16} /> : <AutoIcon />}>
              {suggest.isPending ? "İnceleniyor…" : "Kök neden öner"}
            </Button>
            <Button variant="contained" disabled={create.isPending} onClick={() => create.mutate()}>Problem kaydı aç</Button>
          </Stack>
        </Stack>

        {s && (s.suggestion ? (
          <Alert severity="info" icon={<AutoIcon />} sx={{ mt: 2 }}>
            {s.suggestion.rootCause && <Typography variant="body2" sx={{ mb: 1 }}><b>Olası kök neden:</b> {s.suggestion.rootCause}</Typography>}
            <Typography variant="body2" sx={{ whiteSpace: "pre-line" }}><b>Geçici çözüm:</b> {s.suggestion.workaround}</Typography>
            <Typography variant="caption" component="div" sx={{ mt: 1 }}>
              Kaynak:{" "}
              {s.suggestion.sources.map((x, i) => (
                <span key={x.type + x.id}>
                  {i > 0 && ", "}
                  <Link component="button" variant="caption" onClick={() => nav(x.type === "article" ? `/kb?article=${x.id}` : `/tickets?tab=all&open=${x.id}`)}>
                    {x.title}{x.count && x.count > 1 ? ` (${x.count} talepte)` : ""}
                  </Link>
                </span>
              ))}
              {" · "}{s.mode === "model" ? "Yapay zekâ yazdı, uygulamadan önce doğrulayın." : "En sık kullanılan çözüm notu."}
            </Typography>
          </Alert>
        ) : <Alert severity="warning" sx={{ mt: 2 }}>{s.message}</Alert>)}
        {s?.articleGap && s.articleGap.ticketIds.length > 0 && (
          <Alert severity="warning" sx={{ mt: 1 }} action={
            <Button color="inherit" size="small" disabled={draft.isPending} onClick={() => draft.mutate()}>{draft.isPending ? "Yazılıyor…" : "Makale taslağı yaz"}</Button>
          }>Bu sorun için bilgi bankasında makale yok.</Alert>
        )}
        {error && <Alert severity="error" sx={{ mt: 1 }}>{errorMessage(error)}</Alert>}
      </CardContent>
    </Card>
  );
}

function ProblemDialog({ id, onClose, onChanged }: { id: string; onClose: () => void; onChanged: (message: string) => void }) {
  const q = useQuery({ queryKey: ["problem", id], queryFn: async () => (await api.get<ProblemT>(`/api/problems/${id}`)).data, refetchOnWindowFocus: false });
  return (
    <Dialog open onClose={onClose} maxWidth="md" fullWidth>
      {q.isLoading && <LinearProgress />}
      {q.error && <Alert severity="error">{errorMessage(q.error)}</Alert>}
      {q.data && <ProblemForm p={q.data} onClose={onClose} onChanged={onChanged} />}
    </Dialog>
  );
}

function ProblemForm({ p, onClose, onChanged }: { p: ProblemT; onClose: () => void; onChanged: (message: string) => void }) {
  const qc = useQueryClient();
  const [rootCause, setRootCause] = useState(p.rootCause ?? "");
  const [workaround, setWorkaround] = useState(p.workaround ?? "");
  const [resolution, setResolution] = useState(p.resolution ?? "");
  const [closeTickets, setCloseTickets] = useState(true);
  const done = p.status === "resolved" || p.status === "closed";
  const act = useMutation({
    mutationFn: async (a: { run: () => Promise<unknown>; message: string }) => { await a.run(); return a.message; },
    onSuccess: (m) => { qc.invalidateQueries({ queryKey: ["problem", p.id] }); onChanged(m); },
  });
  const newWorkaround = workaround.trim() !== (p.workaround ?? "") && workaround.trim() !== "";
  const save = () => act.mutate({
    // Geçici çözüm yalnızca değiştiyse gönderilir: her gönderimde talep sahiplerine bildirim gider
    run: () => api.put(`/api/problems/${p.id}`, { rootCause, ...(newWorkaround ? { workaround: workaround.trim() } : {}) }),
    message: newWorkaround ? "Kaydedildi, açık taleplerin sahiplerine duyuruldu" : "Kaydedildi",
  });

  return (
    <>
      <DialogTitle>{p.key} · {p.title} <Chip size="small" sx={{ ml: 1 }} color={STATUS[p.status]?.color ?? "default"} label={STATUS[p.status]?.label ?? p.status} /></DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {p.description && <Typography variant="body2" sx={{ whiteSpace: "pre-line" }}>{p.description}</Typography>}
          <TextField label="Kök neden" multiline minRows={2} value={rootCause} onChange={(e) => setRootCause(e.target.value)} disabled={done} />
          <TextField label="Geçici çözüm" multiline minRows={2} value={workaround} onChange={(e) => setWorkaround(e.target.value)} disabled={done}
            helperText={p.openTicketCount > 0 ? `Kaydedince ${p.openTicketCount} açık talebin sahibine duyurulur.` : undefined} />
          {!done && (
            <Stack direction="row" spacing={1}>
              <Button variant="outlined" disabled={act.isPending} onClick={save}>Kaydet</Button>
              {p.workaround && !p.articleId && (
                <Button disabled={act.isPending} onClick={() => act.mutate({ run: () => api.post(`/api/problems/${p.id}/publish-workaround`), message: "Geçici çözüm bilgi bankasında yayınlandı" })}>
                  Bilgi bankasında yayınla
                </Button>
              )}
            </Stack>
          )}
          <TextField label="Kalıcı çözüm" multiline minRows={2} value={resolution} onChange={(e) => setResolution(e.target.value)} disabled={done} />
          {!done && (
            <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap" }}>
              <Button variant="contained" color="success" disabled={act.isPending || !resolution.trim()}
                onClick={() => act.mutate({ run: () => api.post(`/api/problems/${p.id}/resolve`, { resolution, resolveLinkedTickets: closeTickets }), message: `${p.key} çözüldü` })}>
                Problemi çöz
              </Button>
              <FormControlLabel control={<Switch checked={closeTickets} onChange={(e) => setCloseTickets(e.target.checked)} />} label={`Bağlı açık talepleri de çöz (${p.openTicketCount})`} />
            </Stack>
          )}
          {act.error && <Alert severity="error">{errorMessage(act.error)}</Alert>}
          <Box>
            <Typography variant="subtitle2" sx={{ mb: 0.5 }}>Bağlı talepler ({p.ticketCount})</Typography>
            <Stack spacing={0.25} sx={{ maxHeight: 200, overflow: "auto" }}>
              {p.tickets?.map((t) => (
                <Typography key={t.id} variant="body2">
                  {t.title} <Typography component="span" variant="caption" color="text.secondary">— {t.reporterName}, {TICKET_STATUSES[t.status] ?? t.status}</Typography>
                </Typography>
              ))}
            </Stack>
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions><Button onClick={onClose}>Kapat</Button></DialogActions>
    </>
  );
}
