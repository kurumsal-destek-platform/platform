import { useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Box, Button, ButtonBase, Card, CardContent, Chip, CircularProgress, Dialog, DialogActions, DialogContent, DialogTitle, Drawer, FormControlLabel, IconButton, Link, MenuItem, Snackbar,
  Stack, Switch, Tab, Tabs, TextField, Typography,
} from "@mui/material";
import AutoIcon from "@mui/icons-material/AutoAwesome";
import CloseIcon from "@mui/icons-material/Close";
import TaskIcon from "@mui/icons-material/MoveUp";
import UnlinkIcon from "@mui/icons-material/Close";
import RepeatIcon from "@mui/icons-material/RepeatOutlined";
import { useAuth } from "../auth";
import {
  api, errorMessage, isSupportRole, PRIORITIES, problemDescription, timeAgo, TICKET_STATUSES, trendText, TYPES,
  type ProblemCandidate, type ProblemSuggestion, type ProblemT, type Project, type ProjectDetail,
} from "../api";
import { Trail } from "../components/Trail";
import type { Stage } from "../tickets";
import { EmptyState, ErrorState, ListSkeleton, PageHeader, Section } from "../components/ui";

const STATUS: Record<string, { label: string; color: "warning" | "info" | "success" | "default" }> = {
  analysis: { label: "Analiz ediliyor", color: "warning" }, known_error: { label: "Bilinen hata", color: "info" },
  resolved: { label: "Çözüldü", color: "success" }, closed: { label: "Kapandı", color: "default" },
};
const problemStages = (s: ProblemT["status"]): Stage[] => {
  const at = { analysis: 0, known_error: 1, resolved: 3, closed: 3 }[s];
  return ["Analiz", "Geçici çözüm", "Kalıcı çözüm"].map((label, i) => ({ label, state: i < at ? "done" : i === at ? "current" : "todo" }));
};

// Tekrarlayan sorunlar: aynı sorunu tekrar tekrar çözmek yerine kök nedeni bulmak
export default function ProblemsPage() {
  const { user } = useAuth();
  const qc = useQueryClient();
  const [params, setParams] = useSearchParams();
  const [days, setDays] = useState(30);
  const [toast, setToast] = useState("");
  const [task, setTask] = useState<{ p: ProblemT } | null>(null);
  const tab = params.get("tab") === "kayitlar" ? "kayitlar" : "oneriler";
  const open = params.get("id");
  const go = (p: Record<string, string>) => setParams(p, { replace: true });
  const allowed = isSupportRole(user?.role);

  const candidates = useQuery({ queryKey: ["problemCandidates", days], enabled: allowed, queryFn: async () => (await api.get<ProblemCandidate[]>("/api/problems/candidates", { params: { days } })).data });
  const problems = useQuery({ queryKey: ["problems"], enabled: allowed, queryFn: async () => (await api.get<ProblemT[]>("/api/problems")).data });
  const refresh = () => { for (const k of ["problemCandidates", "problems", "problem"]) qc.invalidateQueries({ queryKey: [k] }); };
  if (!allowed) return <Alert severity="info">Bu ekran destek ekibine açıktır.</Alert>;
  const live = (problems.data ?? []).filter((p) => p.status !== "resolved" && p.status !== "closed").length;

  return (
    <Box>
      <PageHeader title="Tekrarlayan sorunlar" description="Farklı kişilerden gelen, aynı sorunu anlatan talepler burada toplanır. Problem kaydı açıp kök nedeni bir kez çözün." />
      <Tabs value={tab} onChange={(_, v) => go(v === "kayitlar" ? { tab: v } : {})} sx={{ mb: 2.5, borderBottom: 1, borderColor: "divider" }}>
        <Tab value="oneriler" label={`Fark edilenler${candidates.data?.length ? ` (${candidates.data.length})` : ""}`} />
        <Tab value="kayitlar" label={`Problem kayıtları${live ? ` (${live} açık)` : ""}`} />
      </Tabs>

      {tab === "oneriler" ? (<>
        <TextField select size="small" label="Dönem" value={days} onChange={(e) => setDays(Number(e.target.value))} sx={{ minWidth: 150, mb: 2 }}>
          {[7, 30, 60, 90, 180].map((d) => <MenuItem key={d} value={d}>Son {d} gün</MenuItem>)}
        </TextField>
        {candidates.isLoading && <ListSkeleton rows={3} height={190} />}
        <ErrorState error={candidates.error} onRetry={() => candidates.refetch()} />
        {candidates.data?.length === 0 && <Card><EmptyState icon={<RepeatIcon />} title="Tekrarlayan sorun görünmüyor" body="Bu dönemde aynı konuda birden çok talep gelmedi. Daha uzun bir dönem seçebilirsiniz." /></Card>}
        {candidates.data?.[0]?.mode === "keyword" && <Alert severity="info" sx={{ mb: 2 }}>Yapay zekâ servisi şu an kullanılamıyor; gruplar kelime benzerliğiyle bulundu.</Alert>}
        <Box sx={{ display: "grid", gap: 2, gridTemplateColumns: { xs: "minmax(0,1fr)", lg: "repeat(2, minmax(0,1fr))" }, alignItems: "start" }}>
          {candidates.data?.map((c) => (
            <CandidateCard key={c.ticketIds[0]} c={c}
              onCreated={(p, withTask) => { refresh(); if (withTask) setTask({ p }); else { setToast(`${p.key} açıldı`); go({ tab: "kayitlar", id: p.id }); } }} />
          ))}
        </Box>
      </>) : (<>
        {problems.isLoading && <ListSkeleton rows={4} />}
        <ErrorState error={problems.error} onRetry={() => problems.refetch()} />
        {problems.data?.length === 0 && <Card><EmptyState title="Henüz problem kaydı yok" body="Fark edilen bir sorundan tek tıkla kayıt açabilirsiniz." action={<Button variant="outlined" onClick={() => go({})}>Fark edilenlere bak</Button>} /></Card>}
        <Stack component="ul" spacing={1.25} sx={{ m: 0, p: 0, listStyle: "none" }}>
          {problems.data?.map((p) => (
            <Card key={p.id} component="li">
              <ButtonBase onClick={() => go({ tab: "kayitlar", id: p.id })} sx={{ width: "100%", p: 2, display: "flex", gap: 2, flexWrap: "wrap", textAlign: "left", justifyContent: "flex-start", "&:hover": { bgcolor: "action.hover" } }}>
                <Box component="span" sx={{ flex: "1 1 240px", minWidth: 0 }}>
                  <Typography component="span" sx={{ display: "block", fontWeight: 700 }}>{p.title}</Typography>
                  <Typography component="span" variant="body2" color="text.secondary">{p.key} · {p.ticketCount} talep, {p.people} kişi, {p.openTicketCount} açık{p.workItemKey ? ` · görev ${p.workItemKey}` : ""}</Typography>
                </Box>
                <Chip component="span" size="small" color={STATUS[p.status]?.color} label={STATUS[p.status]?.label ?? p.status} />
              </ButtonBase>
            </Card>
          ))}
        </Stack>
      </>)}

      <ProblemDrawer id={open} onClose={() => go({ tab: "kayitlar" })} onChanged={(m) => { refresh(); setToast(m); }} onTask={(p) => setTask({ p })} />
      {task && <TaskDialog p={task.p} onClose={() => { setTask(null); go({ tab: "kayitlar", id: task.p.id }); }} onDone={(key) => { setTask(null); refresh(); setToast(`${key} görevi açıldı`); go({ tab: "kayitlar", id: task.p.id }); }} />}
      <Snackbar open={!!toast} autoHideDuration={4000} onClose={() => setToast("")} message={toast} />
    </Box>
  );
}

function CandidateCard({ c, onCreated }: { c: ProblemCandidate; onCreated: (p: ProblemT, withTask: boolean) => void }) {
  const nav = useNavigate();
  const qc = useQueryClient();
  const suggest = useMutation({ mutationFn: async () => (await api.post<ProblemSuggestion>("/api/problems/suggestion", { ticketIds: c.ticketIds, title: c.title }, { timeout: 90000 })).data });
  const create = useMutation({
    mutationFn: async (_task: boolean) => (await api.post<ProblemT>("/api/problems", { title: c.title, description: problemDescription(c, suggest.data), ticketIds: c.ticketIds, category: c.category, fromRecurring: true })).data,
    onSuccess: (p, withTask) => onCreated(p, withTask),
  });
  const draft = useMutation({
    mutationFn: async () => (await api.post<{ id: string; aiGenerated: boolean }>("/api/insights/knowledge-gaps/draft",
      { topic: suggest.data!.articleGap!.topic, questionIds: [], ticketIds: suggest.data!.articleGap!.ticketIds }, { timeout: 120000 })).data,
    onSuccess: (r) => { qc.invalidateQueries({ queryKey: ["articles"] }); nav(`/kb?article=${r.id}${r.aiGenerated ? "&ai=1" : ""}`); },
  });
  const s = suggest.data;
  const error = suggest.error ?? create.error ?? draft.error;
  const facts: [string, string][] = [["Talep", String(c.count)], ["Kişi", String(c.people)], ["Ort. çözüm", c.avgResolutionHours == null ? "—" : `${c.avgResolutionHours.toLocaleString("tr-TR")} sa`], ["Son görülme", timeAgo(c.last)]];

  return (
    <Card component="article">
      <CardContent sx={{ p: 2.5 }}>
        <Typography variant="h6" component="h2">{c.title}</Typography>
        <Typography variant="body2" color="text.secondary">{c.category}, {trendText(c)}</Typography>
        <Box component="dl" sx={{ m: 0, my: 2, display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(92px, 1fr))", gap: 1.5 }}>
          {facts.map(([k, v]) => <Box key={k}><Typography component="dt" variant="caption" color="text.secondary">{k}</Typography><Typography component="dd" sx={{ m: 0, fontWeight: 700 }}>{v}</Typography></Box>)}
        </Box>
        {c.departments.length > 0 && <Typography variant="body2" sx={{ mb: 1.5 }}><Box component="span" sx={{ color: "text.secondary" }}>Etkilenen: </Box>{c.departments.join(", ")}</Typography>}
        <Typography variant="body2" sx={{ fontWeight: 600 }}>Örnek talepler</Typography>
        <Box component="ul" sx={{ m: 0, pl: 2.25, mb: 2 }}>
          {c.sample.slice(0, 3).map((t) => t && <li key={t.id}><Link component="button" variant="body2" sx={{ textAlign: "left" }} onClick={() => nav(`/tickets?open=${t.id}`)}>{t.title}</Link></li>)}
        </Box>
        <Stack direction="row" sx={{ gap: 1, flexWrap: "wrap" }}>
          <Button variant="contained" disabled={create.isPending} onClick={() => create.mutate(false)}>Problem kaydı oluştur</Button>
          <Button variant="outlined" startIcon={<TaskIcon />} disabled={create.isPending} onClick={() => create.mutate(true)}>Projeye görev aç</Button>
          <Button disabled={suggest.isPending} onClick={() => suggest.mutate()} startIcon={suggest.isPending ? <CircularProgress size={16} /> : <AutoIcon />}>{suggest.isPending ? "İnceleniyor…" : "Kök neden öner"}</Button>
        </Stack>
        {s && (s.suggestion ? (
          <Alert severity="info" icon={<AutoIcon />} sx={{ mt: 2 }}>
            {s.suggestion.rootCause && <Typography variant="body2" sx={{ mb: 1 }}><b>Olası kök neden:</b> {s.suggestion.rootCause}</Typography>}
            <Typography variant="body2" sx={{ whiteSpace: "pre-line" }}><b>Geçici çözüm:</b> {s.suggestion.workaround}</Typography>
            <Typography variant="caption" component="div" sx={{ mt: 1 }}>
              Kaynak:{" "}
              {s.suggestion.sources.map((x, i) => (
                <span key={x.type + x.id}>{i > 0 && ", "}<Link component="button" variant="caption" onClick={() => nav(x.type === "article" ? `/kb?article=${x.id}` : `/tickets?open=${x.id}`)}>{x.title}{x.count && x.count > 1 ? ` (${x.count} talepte)` : ""}</Link></span>
              ))}
              {". "}{s.mode === "model" ? "Yapay zekâ yazdı, uygulamadan önce doğrulayın." : "En sık kullanılan çözüm notu."}
            </Typography>
          </Alert>
        ) : <Alert severity="warning" sx={{ mt: 2 }}>{s.message}</Alert>)}
        {s?.articleGap && s.articleGap.ticketIds.length > 0 && (
          <Alert severity="warning" sx={{ mt: 1 }} action={<Button color="inherit" size="small" disabled={draft.isPending} onClick={() => draft.mutate()}>{draft.isPending ? "Yazılıyor…" : "Makale taslağı yaz"}</Button>}>Bu sorun için bilgi bankasında makale yok.</Alert>
        )}
        {error && <Alert severity="error" sx={{ mt: 1 }}>{errorMessage(error)}</Alert>}
      </CardContent>
    </Card>
  );
}

function ProblemDrawer({ id, onClose, onChanged, onTask }: { id: string | null; onClose: () => void; onChanged: (m: string) => void; onTask: (p: ProblemT) => void }) {
  const q = useQuery({ queryKey: ["problem", id], enabled: !!id, queryFn: async () => (await api.get<ProblemT>(`/api/problems/${id}`)).data, refetchOnWindowFocus: false });
  return (
    <Drawer anchor="right" open={!!id} onClose={onClose} slotProps={{ paper: { role: "dialog", "aria-modal": true, "aria-label": "Problem kaydı", sx: { width: { xs: "100%", md: "min(860px, 90vw)" }, bgcolor: "background.default" } } as object }}>
      {q.isLoading && <Box sx={{ p: 3 }}><ListSkeleton rows={5} height={90} /></Box>}
      {q.error && <Box sx={{ p: 3 }}><ErrorState error={q.error} onRetry={() => q.refetch()} /><Button sx={{ mt: 2 }} onClick={onClose}>Kapat</Button></Box>}
      {q.data && <ProblemPanel key={q.data.id} p={q.data} onClose={onClose} onChanged={onChanged} onTask={() => onTask(q.data!)} />}
    </Drawer>
  );
}

function ProblemPanel({ p, onClose, onChanged, onTask }: { p: ProblemT; onClose: () => void; onChanged: (m: string) => void; onTask: () => void }) {
  const nav = useNavigate();
  const [rootCause, setRootCause] = useState(p.rootCause ?? "");
  const [workaround, setWorkaround] = useState(p.workaround ?? "");
  const [resolution, setResolution] = useState(p.resolution ?? "");
  const [closeTickets, setCloseTickets] = useState(true);
  const done = p.status === "resolved" || p.status === "closed";
  const act = useMutation({ mutationFn: async (a: { run: () => Promise<unknown>; message: string }) => { await a.run(); return a.message; }, onSuccess: onChanged });
  const newWorkaround = workaround.trim() !== (p.workaround ?? "") && workaround.trim() !== "";
  const save = () => act.mutate({
    // Geçici çözüm yalnızca değiştiyse gönderilir: her gönderimde talep sahiplerine bildirim gider
    run: () => api.put(`/api/problems/${p.id}`, { rootCause, ...(newWorkaround ? { workaround: workaround.trim() } : {}) }),
    message: newWorkaround ? "Kaydedildi, açık taleplerin sahiplerine duyuruldu" : "Kaydedildi",
  });
  const dirty = newWorkaround || rootCause !== (p.rootCause ?? "");

  return (<>
    <Box component="header" sx={{ position: "sticky", top: 0, zIndex: 2, bgcolor: "background.paper", borderBottom: 1, borderColor: "divider", px: { xs: 2, sm: 3 }, py: 2 }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: "flex-start" }}>
        <Box sx={{ flex: 1, minWidth: 0 }}>
          <Typography variant="h6" component="h2">{p.title}</Typography>
          <Typography variant="body2" color="text.secondary">{p.key} · {STATUS[p.status]?.label} · {p.people} kişi · {p.ticketCount} talep{p.ownerName ? ` · sorumlu ${p.ownerName}` : ""}{p.priority ? ` · ${PRIORITIES[p.priority]?.toLocaleLowerCase("tr-TR")} öncelik` : ""}</Typography>
        </Box>
        <IconButton aria-label="Kapat" onClick={onClose} autoFocus><CloseIcon /></IconButton>
      </Stack>
      <Box sx={{ mt: 1.5, maxWidth: 440 }}><Trail stages={problemStages(p.status)} /></Box>
    </Box>
    <Stack spacing={2} sx={{ p: { xs: 1.5, sm: 3 } }}>
      {act.error && <Alert severity="error">{errorMessage(act.error)}</Alert>}
      {p.description && <Section title="Özet" dense><Typography variant="body2" sx={{ whiteSpace: "pre-line" }}>{p.description}</Typography></Section>}
      <Section title="Kök neden ve geçici çözüm" hint={!done && p.openTicketCount > 0 ? `Geçici çözümü kaydedince ${p.openTicketCount} açık talebin sahibine duyurulur.` : undefined}>
        <Stack spacing={2}>
          <TextField label="Kök neden" multiline minRows={2} value={rootCause} onChange={(e) => setRootCause(e.target.value)} disabled={done} />
          <TextField label="Geçici çözüm" multiline minRows={2} value={workaround} onChange={(e) => setWorkaround(e.target.value)} disabled={done} />
          <Stack direction="row" sx={{ gap: 1, flexWrap: "wrap" }}>
            {!done && <Button variant="outlined" disabled={act.isPending || !dirty} onClick={save}>Kaydet</Button>}
            {!done && p.workaround && !p.articleId && <Button disabled={act.isPending} onClick={() => act.mutate({ run: () => api.post(`/api/problems/${p.id}/publish-workaround`), message: "Geçici çözüm bilgi bankasında yayınlandı" })}>Bilgi bankasında yayınla</Button>}
            {p.articleId && <Button onClick={() => nav(`/kb?article=${p.articleId}`)}>Yayınlanan makaleyi aç</Button>}
          </Stack>
        </Stack>
      </Section>
      <Section title="Kalıcı çözüm" action={p.workItemKey
        ? <Button size="small" onClick={() => nav(`/projects/${p.workItemKey!.split("-")[0]}?item=${p.workItemKey}`)}>Görev: {p.workItemKey}</Button>
        : !done && <Button size="small" startIcon={<TaskIcon />} onClick={onTask}>Projeye görev aç</Button>}>
        <Stack spacing={1.5}>
          <TextField label="Ne yapıldı?" multiline minRows={2} value={resolution} onChange={(e) => setResolution(e.target.value)} disabled={done} />
          {!done && (
            <Stack direction="row" sx={{ alignItems: "center", flexWrap: "wrap", gap: 1 }}>
              <Button variant="contained" disabled={act.isPending || !resolution.trim()} onClick={() => act.mutate({ run: () => api.post(`/api/problems/${p.id}/resolve`, { resolution, resolveLinkedTickets: closeTickets }), message: `${p.key} çözüldü` })}>Problemi çöz</Button>
              <FormControlLabel control={<Switch checked={closeTickets} onChange={(e) => setCloseTickets(e.target.checked)} />} label={`Bağlı açık talepleri de çöz (${p.openTicketCount})`} />
            </Stack>
          )}
        </Stack>
      </Section>
      <Section title={`Bağlı talepler (${p.ticketCount})`} dense>
        <Box component="ul" sx={{ m: 0, p: 0, listStyle: "none" }}>
          {p.tickets?.map((t) => (
            <Box key={t.id} component="li" sx={{ display: "flex", alignItems: "center", gap: 1, py: 0.75, "& + &": { borderTop: 1, borderColor: "divider" } }}>
              <Box sx={{ flex: 1, minWidth: 0 }}>
                <Link component="button" variant="body2" sx={{ textAlign: "left", fontWeight: 600 }} onClick={() => nav(`/tickets?open=${t.id}`)}>{t.title}</Link>
                <Typography variant="caption" color="text.secondary" component="div">{t.reporterName}, {TICKET_STATUSES[t.status] ?? t.status}, {timeAgo(t.createdAt)}</Typography>
              </Box>
              {!done && <IconButton size="small" aria-label={`${t.title}: bağlantıyı kaldır`} title="Bağlantıyı kaldır" disabled={act.isPending} onClick={() => act.mutate({ run: () => api.delete(`/api/problems/${p.id}/tickets/${t.id}`), message: "Talep bu problemden ayrıldı" })}><UnlinkIcon fontSize="small" /></IconButton>}
            </Box>
          ))}
        </Box>
      </Section>
    </Stack>
  </>);
}

function TaskDialog({ p, onClose, onDone }: { p: ProblemT; onClose: () => void; onDone: (key: string) => void }) {
  const [projectKey, setProjectKey] = useState("");
  const [type, setType] = useState("Bug");
  const [assignee, setAssignee] = useState("");
  const projects = useQuery({ queryKey: ["projects"], queryFn: async () => (await api.get<Project[]>("/api/projects")).data });
  const managed = projects.data?.filter((x) => x.myRole === "Manager") ?? [];
  const detail = useQuery({ queryKey: ["project", projectKey], enabled: !!projectKey, queryFn: async () => (await api.get<ProjectDetail>(`/api/projects/${projectKey}`)).data });
  const m = useMutation({ mutationFn: async () => (await api.post<{ key: string }>(`/api/problems/${p.id}/work-item`, { projectKey, type, assigneeId: assignee || null })).data, onSuccess: (r) => onDone(r.key) });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{p.key} için görev aç</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {m.error && <Alert severity="error">{errorMessage(m.error)}</Alert>}
          {projects.data && !managed.length ? <Alert severity="info">Görev açmak için bir projenin yöneticisi olmanız gerekir. {p.key} kaydı oluşturuldu; görevi proje yöneticisi ekleyebilir.</Alert> : (<>
            <TextField select label="Proje" value={projectKey} onChange={(e) => { setProjectKey(e.target.value); setAssignee(""); }}>{managed.map((x) => <MenuItem key={x.key} value={x.key}>{x.key} · {x.name}</MenuItem>)}</TextField>
            <TextField select label="Tür" value={type} onChange={(e) => setType(e.target.value)}>{TYPES.filter((t) => t !== "Epic" && t !== "Subtask").map((t) => <MenuItem key={t} value={t}>{t}</MenuItem>)}</TextField>
            <TextField select label="Atanan" value={assignee} disabled={!detail.data} onChange={(e) => setAssignee(e.target.value)} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}><MenuItem value="">Atanmadı</MenuItem>{detail.data?.members.map((x) => <MenuItem key={x.userId} value={x.userId}>{x.fullName}</MenuItem>)}</TextField>
          </>)}
        </Stack>
      </DialogContent>
      <DialogActions><Button onClick={onClose}>{managed.length ? "Şimdilik geç" : "Kapat"}</Button>{managed.length > 0 && <Button variant="contained" disabled={!projectKey || m.isPending} onClick={() => m.mutate()}>Görev aç</Button>}</DialogActions>
    </Dialog>
  );
}
