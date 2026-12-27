import { useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Alert, Box, Button, Drawer, IconButton, Link, MenuItem, Stack, TextField, Tooltip, Typography } from "@mui/material";
import ConvertIcon from "@mui/icons-material/MoveUp";
import ArticleIcon from "@mui/icons-material/ArticleOutlined";
import CloseIcon from "@mui/icons-material/Close";
import LinkIcon from "@mui/icons-material/LinkOutlined";
import { api, errorMessage, isSupportRole, MANUAL_STATUSES, PRIORITIES, TICKET_STATUSES, TYPES, type Project, type ProjectDetail, type RequestTypeT, type Ticket } from "../api";
import { useAuth } from "../auth";
import { isTicketOpen } from "../tickets";
import ApprovalTimeline from "./ApprovalTimeline";
import Attachments from "./Attachments";
import SmartAssign from "./SmartAssign";
import TicketConversation from "./TicketConversation";
import { TicketTrail } from "./Trail";
import { CsatStars, SlaPanel } from "./SlaCsat";
import { Person } from "./common";
import { MergeButton, Watchers } from "./TicketExtras";
import { ExpertsButton } from "./ExpertsDialog";
import { copyText } from "./ui";

// Talep detayı: listeden ayrılmadan sağdan açılan geniş panel. Solda konuşma, sağda özellikler.
export default function TicketDialog({ ticket, onClose, created }: { ticket: Ticket | null; onClose: () => void; created?: boolean }) {
  return (
    <Drawer anchor="right" open={!!ticket} onClose={onClose}
      slotProps={{ paper: { role: "dialog", "aria-modal": true, "aria-labelledby": "talep-baslik", sx: { width: { xs: "100%", md: "min(1120px, 92vw)" }, bgcolor: "background.default" } } as object }}>
      {ticket && <TicketPanel key={ticket.id} ticket={ticket} onClose={onClose} created={created} />}
    </Drawer>
  );
}

function Prop({ label, children }: { label: string; children: ReactNode }) {
  return (
    <Box sx={{ display: "grid", gridTemplateColumns: "104px minmax(0, 1fr)", gap: 1, alignItems: "center", minHeight: 34 }}>
      <Typography variant="body2" color="text.secondary">{label}</Typography>
      <Box sx={{ minWidth: 0 }}>{children}</Box>
    </Box>
  );
}
const Panel = ({ children }: { children: ReactNode }) => <Box sx={{ bgcolor: "background.paper", border: 1, borderColor: "divider", borderRadius: "12px", p: { xs: 1.75, sm: 2.25 } }}>{children}</Box>;

function TicketPanel({ ticket, onClose, created }: { ticket: Ticket; onClose: () => void; created?: boolean }) {
  const { user } = useAuth();
  const nav = useNavigate();
  const qc = useQueryClient();
  const support = isSupportRole(user?.role);
  const canWork = support || ticket.assigneeId === user?.id;
  const [converting, setConverting] = useState(false);
  const [assignedTo, setAssignedTo] = useState("");
  const [copied, setCopied] = useState(false);
  const types = useQuery({ queryKey: ["requestTypes"], enabled: !!ticket.requestTypeId, queryFn: async () => (await api.get<RequestTypeT[]>("/api/request-types")).data });
  const typeName = types.data?.find((t) => t.id === ticket.requestTypeId)?.name;
  const workKey = ticket.workItemKey;
  const pending = ticket.status === "pending_approval";
  const status = useMutation({
    mutationFn: async (s: string) => api.patch(`/api/tickets/${ticket.id}/status`, { status: s }),
    onSuccess: () => { for (const k of ["allTickets", "myTickets", "ticket"]) qc.invalidateQueries({ queryKey: [k] }); },
  });
  const go = (to: string) => { onClose(); nav(to); };

  const side = (
    <Stack spacing={2}>
      <Panel>
        <Stack spacing={0.75}>
          <Prop label="Durum">
            {canWork && !pending
              ? <TextField select size="small" fullWidth value={ticket.status} disabled={status.isPending} onChange={(e) => status.mutate(e.target.value)} slotProps={{ htmlInput: { "aria-label": "Durum" } }}>
                  {MANUAL_STATUSES.map((k) => <MenuItem key={k} value={k}>{TICKET_STATUSES[k]}</MenuItem>)}
                </TextField>
              : <Typography variant="body2" sx={{ fontWeight: 600 }}>{TICKET_STATUSES[ticket.status] ?? ticket.status}</Typography>}
          </Prop>
          <Prop label="Atanan"><Person name={assignedTo || ticket.assigneeName} /></Prop>
          <Prop label="Açan"><Person name={ticket.reporterName} /></Prop>
          <Prop label="Öncelik"><Typography variant="body2">{PRIORITIES[ticket.priority] ?? ticket.priority}</Typography></Prop>
          <Prop label="Kategori"><Typography variant="body2">{ticket.category}</Typography></Prop>
          {typeName && <Prop label="Talep türü"><Typography variant="body2">{typeName}</Typography></Prop>}
          <Prop label="Açılış"><Typography variant="body2">{new Date(ticket.createdAt).toLocaleString("tr-TR", { dateStyle: "medium", timeStyle: "short" })}</Typography></Prop>
          {workKey && <Prop label="Görev"><Link component="button" variant="body2" onClick={() => go(`/projects/${workKey.split("-")[0]}?item=${workKey}`)}>{workKey}</Link></Prop>}
          {ticket.incidentId && <Prop label="Büyük olay">{support ? <Link component="button" variant="body2" onClick={() => go("/incidents")}>Bağlı olayı aç</Link> : <Typography variant="body2">Bilinen bir soruna bağlı</Typography>}</Prop>}
          {ticket.problemId && support && <Prop label="Problem"><Link component="button" variant="body2" onClick={() => go(`/problems?id=${ticket.problemId}`)}>Problem kaydını aç</Link></Prop>}
        </Stack>
        {status.error && <Alert severity="error" sx={{ mt: 1.5 }}>{errorMessage(status.error)}</Alert>}
      </Panel>
      {ticket.sla && ticket.sla.resolution !== "none" && <Panel><SlaPanel ticket={ticket} /></Panel>}
      {support && !ticket.incidentId && isTicketOpen(ticket.status) && <Panel><SmartAssign ticket={ticket} onAssigned={setAssignedTo} /></Panel>}
      {ticket.csat && (
        <Panel>
          <Typography variant="subtitle2" component="h3">Memnuniyet</Typography>
          <CsatStars value={ticket.csat.rating} />
          {ticket.csat.comment && <Typography variant="body2" sx={{ mt: 0.5 }}>“{ticket.csat.comment}”</Typography>}
        </Panel>
      )}
      <Panel><Watchers ticket={ticket} isSupport={support} /></Panel>
      <Panel><Attachments basePath={`/api/tickets/${ticket.id}`} /></Panel>
      {support && (
        <Panel>
          {converting ? <ConvertForm ticket={ticket} onDone={() => setConverting(false)} /> : (
            <Stack spacing={1} sx={{ alignItems: "flex-start" }}>
              <ExpertsButton area={ticket.category} title={ticket.title} description={ticket.description} />
              <MergeButton ticket={ticket} onMerged={(id) => go(`/tickets?open=${id}`)} />
              {!workKey && (
                <Tooltip title="Geliştirme işi gerekiyorsa projeye görev olarak aktarın; talep ve görev birbirine bağlı kalır.">
                  <Button variant="outlined" startIcon={<ConvertIcon />} onClick={() => setConverting(true)}>Göreve çevir</Button>
                </Tooltip>
              )}
            </Stack>
          )}
        </Panel>
      )}
    </Stack>
  );

  return (<>
    <Box component="header" sx={{ position: "sticky", top: 0, zIndex: 2, bgcolor: "background.paper", borderBottom: 1, borderColor: "divider", px: { xs: 2, sm: 3 }, py: 1.75 }}>
      <Stack direction="row" spacing={0.5} sx={{ alignItems: "flex-start" }}>
        <Typography id="talep-baslik" variant="h6" component="h2" sx={{ flex: 1, minWidth: 0, overflowWrap: "anywhere", lineHeight: 1.3, pt: 0.5 }}>{ticket.title}</Typography>
        <Tooltip title={copied ? "Kopyalandı" : "Bağlantıyı kopyala"}>
          <IconButton aria-label="Talebin bağlantısını kopyala" onClick={async () => setCopied(await copyText(`${window.location.origin}/tickets?open=${ticket.id}`))}><LinkIcon /></IconButton>
        </Tooltip>
        <IconButton aria-label="Kapat" onClick={onClose} autoFocus><CloseIcon /></IconButton>
      </Stack>
      <Box sx={{ mt: 1.5, maxWidth: 620 }}><TicketTrail ticket={ticket} /></Box>
    </Box>
    <Box sx={{ p: { xs: 1.5, sm: 3 }, display: "grid", gap: 2, gridTemplateColumns: { xs: "minmax(0, 1fr)", md: "minmax(0, 1fr) 340px" }, alignItems: "start" }}>
      <Stack spacing={2} sx={{ minWidth: 0 }}>
        {created && <Alert severity="success">{pending ? "Talebiniz alındı ve onaya gönderildi. Karar verilince haber alacaksınız." : "Talebiniz alındı. Gelişmeleri buradan ve e-postayla takip edebilirsiniz."}</Alert>}
        {ticket.mergedIntoId && <Alert severity="info" action={<Button color="inherit" size="small" onClick={() => go(`/tickets?open=${ticket.mergedIntoId}`)}>Ana talebi aç</Button>}>Bu talep başka bir taleple birleştirildi.</Alert>}
        <Panel>
          <Typography variant="subtitle1" component="h3" sx={{ mb: 0.75 }}>Açıklama</Typography>
          <Typography variant="body2" sx={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere", lineHeight: 1.65 }}>{ticket.description || "Açıklama yazılmamış."}</Typography>
        </Panel>
        {(ticket.approvalStatus || pending) && <Panel><Typography variant="subtitle1" component="h3" sx={{ mb: 1.5 }}>Onay adımları</Typography><ApprovalTimeline ticketId={ticket.id} /></Panel>}
        <Panel><TicketConversation ticket={ticket} isSupport={canWork} /></Panel>
        {(canWork && !pending || ticket.resolutionNote) && <Panel><ResolutionSection key={ticket.status} ticket={ticket} canResolve={canWork} isManager={support} onClose={onClose} /></Panel>}
      </Stack>
      {side}
    </Box>
  </>);
}

function ConvertForm({ ticket, onDone }: { ticket: Ticket; onDone: () => void }) {
  const qc = useQueryClient();
  const nav = useNavigate();
  const [projectKey, setProjectKey] = useState("");
  const [type, setType] = useState(ticket.category === "Diğer" ? "Task" : "Bug");
  const [assignee, setAssignee] = useState("");
  const [error, setError] = useState("");

  const projects = useQuery({ queryKey: ["projects"], queryFn: async () => (await api.get<Project[]>("/api/projects")).data });
  const managed = projects.data?.filter((p) => p.myRole === "Manager") ?? [];
  const detail = useQuery({
    queryKey: ["project", projectKey],
    queryFn: async () => (await api.get<ProjectDetail>(`/api/projects/${projectKey}`)).data,
    enabled: !!projectKey,
  });

  const convert = useMutation({
    mutationFn: async () => (await api.post<{ workItemKey: string; projectKey: string }>(
      `/api/tickets/${ticket.id}/convert`, { projectKey, type, assigneeId: assignee || null })).data,
    onSuccess: (r) => {
      qc.invalidateQueries({ queryKey: ["allTickets"] });
      qc.invalidateQueries({ queryKey: ["myTickets"] });
      qc.invalidateQueries({ queryKey: ["items", r.projectKey] });
      onDone();
      nav(`/projects/${r.projectKey}?item=${r.workItemKey}`);
    },
    onError: (e) => setError(errorMessage(e)),
  });

  return (
    <Stack spacing={2}>
      <Typography variant="subtitle2" component="h4">Göreve çevir</Typography>
      {error && <Alert severity="error">{error}</Alert>}
      {projects.data && managed.length === 0 && <Alert severity="info">Yöneticisi olduğunuz bir proje yok.</Alert>}
      <Stack spacing={1.5}>
        <TextField select size="small" label="Proje" value={projectKey} onChange={(e) => { setProjectKey(e.target.value); setAssignee(""); }} >
          {managed.map((p) => <MenuItem key={p.key} value={p.key}>{p.key} · {p.name}</MenuItem>)}
        </TextField>
        <TextField select size="small" label="Tür" value={type} onChange={(e) => setType(e.target.value)} >
          {TYPES.filter((t) => t !== "Epic").map((t) => <MenuItem key={t} value={t}>{t}</MenuItem>)}
        </TextField>
        <TextField select size="small" label="Atanan" value={assignee} onChange={(e) => setAssignee(e.target.value)} disabled={!detail.data}>
          <MenuItem value="">Atanmadı</MenuItem>
          {detail.data?.members.map((m) => <MenuItem key={m.userId} value={m.userId}>{m.fullName}</MenuItem>)}
        </TextField>
      </Stack>
      <Stack direction="row" spacing={1}>
        <Button variant="contained" disabled={!projectKey || convert.isPending} onClick={() => convert.mutate()}>Görev oluştur</Button>
        <Button onClick={onDone}>Vazgeç</Button>
      </Stack>
    </Stack>
  );
}

// Çözüm notu + "Çözüldü" + (yönetici) bilgi bankasına makale
function ResolutionSection({ ticket, canResolve, isManager, onClose }: {
  ticket: Ticket; canResolve: boolean; isManager: boolean; onClose: () => void;
}) {
  const qc = useQueryClient();
  const nav = useNavigate();
  const [note, setNote] = useState(ticket.resolutionNote ?? "");
  const [status, setStatus] = useState(ticket.status);
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const resolved = status === "resolved" || status === "closed";

  const refresh = () => {
    qc.invalidateQueries({ queryKey: ["allTickets"] });
    qc.invalidateQueries({ queryKey: ["myTickets"] });
  };
  const setSt = useMutation({
    mutationFn: async (s: string) => (await api.patch<Ticket>(`/api/tickets/${ticket.id}/status`, { status: s, resolutionNote: note })).data,
    onSuccess: (t) => { setStatus(t.status); refresh(); setMsg({ ok: true, text: `Durum: ${TICKET_STATUSES[t.status]}` }); },
    onError: (e) => setMsg({ ok: false, text: errorMessage(e) }),
  });
  const toArticle = useMutation({
    mutationFn: async () => (await api.post<{ id: string; alreadyExists: boolean }>(`/api/tickets/${ticket.id}/to-article`)).data,
    onSuccess: (r) => {
      qc.invalidateQueries({ queryKey: ["articles"] });
      onClose();
      nav(`/kb?article=${r.id}`);
    },
    onError: (e) => setMsg({ ok: false, text: errorMessage(e) }),
  });

  if (!canResolve)
    return ticket.resolutionNote ? (
      <Box>
        <Typography variant="subtitle1" component="h3">Çözüm</Typography>
        <Typography variant="body2" sx={{ whiteSpace: "pre-wrap" }}>{ticket.resolutionNote}</Typography>
      </Box>
    ) : null;

  return (
    <Stack spacing={1.5}>
      <Typography variant="subtitle1" component="h3">Çözüm</Typography>
      {msg && <Alert severity={msg.ok ? "success" : "error"}>{msg.text}</Alert>}
      <TextField multiline minRows={2} size="small" label="Çözüm notu" placeholder="Sorun nasıl çözüldü? Bu not bilgi bankası makalesine dönüşebilir."
        value={note} onChange={(e) => setNote(e.target.value)} />
      <Stack direction="row" spacing={1} sx={{ flexWrap: "wrap", rowGap: 1 }}>
        {!resolved ? (
          <>
            {status !== "in_progress" && <Button size="small" variant="outlined" onClick={() => setSt.mutate("in_progress")}>İşleme al</Button>}
            <Button size="small" variant="contained" color="success" disabled={!note.trim() || setSt.isPending}
              onClick={() => setSt.mutate("resolved")}>Çözüldü olarak işaretle</Button>
          </>
        ) : (
          <>
            <Button size="small" variant="outlined" onClick={() => setSt.mutate(status)}>Notu kaydet</Button>
            {status === "resolved" && <Button size="small" onClick={() => setSt.mutate("closed")}>Kapat</Button>}
            <Button size="small" color="warning" onClick={() => setSt.mutate("in_progress")}>Yeniden aç</Button>
            {isManager && (
              <Button size="small" variant="contained" startIcon={<ArticleIcon />} disabled={!note.trim() || toArticle.isPending}
                onClick={() => toArticle.mutate()}>Makaleye dönüştür</Button>
            )}
          </>
        )}
      </Stack>
      {resolved && isManager && (
        <Typography variant="caption" color="text.secondary">
          Makale taslak olarak oluşur; bilgi bankasında düzenleyip yayınladığınızda çalışanlar ve asistan kullanabilir.
        </Typography>
      )}
    </Stack>
  );
}
