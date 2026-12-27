import { useState, type ReactNode } from "react";
import { Link as RouterLink, useNavigate } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Box, Button, ButtonBase, Card, InputAdornment, Skeleton, Stack, TextField, Typography } from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import ForwardIcon from "@mui/icons-material/ArrowForwardRounded";
import { api, isManagerRole, isSupportRole, statusLabel, timeAgo, trendText, type Dashboard, type ProblemCandidate, type Project, type RequestTypeT, type SlaRiskT, type Ticket, type TicketPage, type WorkItem } from "../api";
import { useAuth } from "../auth";
import { currentStage, ticketLink } from "../tickets";
import { TypeIcon as WorkTypeIcon } from "../components/common";
import { StatCard } from "../components/charts";
import { usePendingApprovals } from "../components/Layout";
import { TicketTrail } from "../components/Trail";
import { EmptyState, ErrorState, ListSkeleton, Section } from "../components/ui";
import { TypeGrid } from "./NewTicketPage";

const greeting = () => { const h = new Date().getHours(); return h < 6 ? "İyi geceler" : h < 12 ? "Günaydın" : h < 18 ? "İyi günler" : "İyi akşamlar"; };
const openish = (t: Ticket) => !["resolved", "closed"].includes(t.status);
const get = async <T,>(url: string, params?: object) => (await api.get<T>(url, { params })).data;

export default function HomePage() {
  const { user } = useAuth();
  const support = isSupportRole(user?.role), manager = isManagerRole(user?.role);
  const first = user?.fullName.split(" ")[0];
  return (
    <Box>
      <Typography component="h1" sx={{ fontSize: { xs: 27, md: 34 }, fontWeight: 800, letterSpacing: -1, lineHeight: 1.15 }}>{greeting()}, {first}</Typography>
      {support ? <Typography color="text.secondary" sx={{ mt: 0.5, mb: 3 }}>{manager ? "Ekibinizin durumu ve kararınızı bekleyenler." : "Önce bakmanız gerekenler aşağıda."}</Typography> : <Ask />}
      {manager && <ManagerNumbers />}
      {!support && <Catalog />}
      <Box sx={{ display: "flex", flexDirection: { xs: "column", lg: "row" }, gap: 2, alignItems: { xs: "stretch", lg: "flex-start" } }}>
        <Stack spacing={2} sx={{ flex: "1.55 1 0", minWidth: 0 }}>
          {support ? <AgentQueue /> : <MyRequests />}
          {manager && <TopProblem />}
        </Stack>
        <Stack spacing={2} sx={{ flex: "1 1 0", minWidth: 0, "&:empty": { display: "none" } }}>
          <ApprovalsBox />
          {support && <MyRequests short />}
          <MyWork />
        </Stack>
      </Box>
    </Box>
  );
}

// Çalışan: önce bilgi bankasında ara; bulunmazsa talep aç
function Ask() {
  const nav = useNavigate();
  const [q, setQ] = useState("");
  return (
    <Box component="form" role="search" onSubmit={(e) => { e.preventDefault(); nav("/assistant", { state: q.trim() ? { question: q.trim() } : undefined }); }} sx={{ mt: 1.5, mb: 3, maxWidth: 680 }}>
      <TextField fullWidth value={q} onChange={(e) => setQ(e.target.value)} placeholder="Sorununuzu yazın, önce hazır çözüme bakalım"
        slotProps={{ htmlInput: { "aria-label": "Sorununuzu yazın" }, input: { sx: { bgcolor: "background.paper", height: 56, borderRadius: 3 }, startAdornment: <InputAdornment position="start"><SearchIcon /></InputAdornment>, endAdornment: <Button type="submit" variant="contained">Sor</Button> } }} />
    </Box>
  );
}

function Catalog() {
  const nav = useNavigate();
  const q = useQuery({ queryKey: ["requestTypes"], queryFn: () => get<RequestTypeT[]>("/api/request-types") });
  return (
    <Box component="section" aria-labelledby="katalog" sx={{ mb: 3 }}>
      <Typography id="katalog" variant="subtitle1" component="h2" sx={{ mb: 1.25 }}>Neye ihtiyacınız var?</Typography>
      {q.isLoading ? <ListSkeleton rows={2} height={92} /> : <TypeGrid types={(q.data ?? []).slice(0, 5)} onPick={(id) => nav(`/tickets/new?type=${id}`)} />}
      {(q.data?.length ?? 0) > 5 && <Button sx={{ mt: 1 }} onClick={() => nav("/tickets/new")}>Tüm başlıkları göster</Button>}
    </Box>
  );
}

const Row = ({ to, children }: { to: string; children: ReactNode }) => (
  <Box component="li" sx={{ "& + &": { borderTop: 1, borderColor: "divider" } }}>
    <ButtonBase component={RouterLink} to={to} sx={{ width: "100%", display: "flex", gap: 1.5, alignItems: "center", textAlign: "left", py: 1.25, px: 1, mx: -1, boxSizing: "content-box", borderRadius: 2, "&:hover": { bgcolor: "action.hover" } }}>{children}</ButtonBase>
  </Box>
);
const Rows = ({ children }: { children: ReactNode }) => <Box component="ul" sx={{ m: 0, p: 0, listStyle: "none" }}>{children}</Box>;

function MyRequests({ short }: { short?: boolean }) {
  const { user } = useAuth();
  const nav = useNavigate();
  const q = useQuery({ queryKey: ["myTickets"], queryFn: () => get<Ticket[]>("/api/tickets/mine") });
  const mine = (q.data ?? []).filter((t) => t.reporterId === user?.id);
  const open = mine.filter(openish).slice(0, short ? 3 : 5);
  const link = `/tickets${isSupportRole(user?.role) ? "?tab=mine" : ""}`;
  return (
    <Section title="Takip ettiğiniz talepler" action={mine.length > 0 && <Button size="small" component={RouterLink} to={link}>Tümü</Button>} dense>
      {q.isLoading && <ListSkeleton rows={2} />}
      <ErrorState error={q.error} onRetry={() => q.refetch()} />
      {q.data && !open.length && <EmptyState compact title="Açık talebiniz yok" body={mine.length ? "Son talepleriniz çözüldü." : "Bir sorun olduğunda buradan adım adım izleyebilirsiniz."} action={short ? undefined : <Button variant="outlined" onClick={() => nav("/tickets/new")}>Yeni talep</Button>} />}
      <Rows>
        {open.map((t) => (
          <Row key={t.id} to={`/tickets?open=${t.id}`}>
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <Typography variant="body2" noWrap sx={{ fontWeight: 600 }}>{t.title}</Typography>
              <Typography variant="caption" color="text.secondary">{currentStage(t).label} · {timeAgo(t.createdAt)}</Typography>
            </Box>
            <Box sx={{ width: short ? 110 : { xs: 112, sm: 170 }, flexShrink: 0 }}><TicketTrail ticket={t} compact /></Box>
          </Row>
        ))}
      </Rows>
    </Section>
  );
}

function ApprovalsBox() {
  const q = usePendingApprovals();
  if (!q.data?.length) return null;
  return (
    <Section title={`Onayınızı bekleyen ${q.data.length} talep`} action={<Button size="small" variant="contained" component={RouterLink} to="/approvals">Karar ver</Button>} dense sx={{ borderColor: "primary.main" }}>
      <Rows>{q.data.slice(0, 3).map((a) => (
        <Row key={a.id} to="/approvals">
          <Box sx={{ minWidth: 0 }}><Typography variant="body2" noWrap sx={{ fontWeight: 600 }}>{a.ticketTitle}</Typography><Typography variant="caption" color="text.secondary">{[a.requester, a.typeName, timeAgo(a.createdAt)].filter(Boolean).join(" · ")}</Typography></Box>
        </Row>
      ))}</Rows>
    </Section>
  );
}

// Destek ekibi: süresi aşılan ve dolmak üzere olan talepler önce gelir
function AgentQueue() {
  const nav = useNavigate();
  const all = useQuery({ queryKey: ["allTickets", "home"], queryFn: () => get<TicketPage>("/api/tickets", { page: 1, pageSize: 100, open: true }) });
  const risk = useQuery({ queryKey: ["slaRisk", "home"], queryFn: () => get<SlaRiskT[]>("/api/sla-risk/open", { take: 20 }), retry: false });
  const items = all.data?.items ?? [];
  const score = (t: Ticket) => (t.sla?.resolution === "breached" || t.sla?.response === "breached" ? 3 : 0) + (t.sla?.resolution === "at_risk" || t.sla?.response === "at_risk" ? 2 : 0)
    + (t.priority === "Critical" ? 1.5 : t.priority === "High" ? 1 : 0) + (t.assigneeId ? 0 : 0.5);
  const first = [...items].sort((a, b) => score(b) - score(a)).slice(0, 7);
  const riskOf = new Map((Array.isArray(risk.data) ? risk.data : []).map((r) => [r.id, r]));
  const why = (t: Ticket) => t.sla?.resolution === "breached" || t.sla?.response === "breached" ? "SLA süresi aşıldı"
    : t.sla?.resolution === "at_risk" || t.sla?.response === "at_risk" ? "SLA süresi dolmak üzere"
      : riskOf.get(t.id)?.high ? `SLA'yı aşma olasılığı %${Math.round(riskOf.get(t.id)!.risk * 100)}` : !t.assigneeId ? "Kimse üstlenmedi" : currentStage(t).label;
  return (<>
    <Box sx={{ display: "grid", gap: 1.5, gridTemplateColumns: { xs: "1fr 1fr", sm: "repeat(4, 1fr)" } }}>
      <StatCard label="Açık talep" value={all.data?.total ?? "…"} onClick={() => nav("/tickets?acik=1")} />
      <StatCard label="Atanmamış" value={all.data ? items.filter((t) => !t.assigneeId).length : "…"} onClick={() => nav("/tickets?acik=1")} />
      <StatCard label="Süresi doluyor" value={all.data?.counts.atRisk ?? "…"} onClick={() => nav("/tickets?sla=at_risk")} />
      <StatCard label="Süresi aşılan" value={all.data?.counts.breached ?? "…"} color={all.data?.counts.breached ? "error.main" : undefined} onClick={() => nav("/tickets?sla=breached")} />
    </Box>
    <Section title="Önce bunlara bakın" hint="SLA durumu, öncelik ve atamaya göre sıralandı." action={<Button size="small" component={RouterLink} to="/tickets?acik=1">Tüm kuyruk</Button>}>
      {all.isLoading && <ListSkeleton rows={5} />}
      <ErrorState error={all.error} onRetry={() => all.refetch()} />
      {all.data && !first.length && <EmptyState compact title="Kuyruk boş" body="Açık talep kalmadı." />}
      <Rows>
        {first.map((t) => (
          <Row key={t.id} to={ticketLink(t.id, true)}>
            <Box sx={{ width: 4, alignSelf: "stretch", borderRadius: 2, bgcolor: score(t) >= 3 ? "error.main" : score(t) >= 2 ? "warning.main" : "divider" }} />
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <Typography variant="body2" noWrap sx={{ fontWeight: 600 }}>{t.title}</Typography>
              <Typography variant="caption" color="text.secondary" component="div" noWrap>{why(t)} · {t.assigneeName ?? "Atanmadı"} · {timeAgo(t.createdAt)}</Typography>
            </Box>
            <ForwardIcon sx={{ fontSize: 18, color: "text.secondary" }} />
          </Row>
        ))}
      </Rows>
    </Section>
  </>);
}

function ManagerNumbers() {
  const nav = useNavigate();
  const q = useQuery({ queryKey: ["dashboard"], queryFn: () => get<Dashboard>("/api/dashboard/summary") });
  if (q.error) return null;
  // Yer önceden ayrılır; veri gelince sayfa aşağı kaymaz
  if (!q.data) return <Skeleton variant="rounded" sx={{ mb: 2, borderRadius: "12px", height: { xs: 124, sm: 64 } }} />;
  const s = q.data.selfService, t = q.data.tickets;
  return (
    <Card sx={{ mb: 2, p: 2, display: "flex", flexWrap: "wrap", columnGap: 4, rowGap: 1, alignItems: "center" }}>
      <Typography variant="body2">Ortalama çözüm <b>{t.avgResolutionHours == null ? "—" : `${t.avgResolutionHours.toLocaleString("tr-TR", { maximumFractionDigits: 1 })} saat`}</b></Typography>
      <Typography variant="body2">Talep açılmadan çözülen <b>{s.solvedWithoutTicket}</b> (%{Math.round(s.deflectionRate)})</Typography>
      <Typography variant="body2">Geciken görev <b>{q.data.workItems.overdue}</b></Typography>
      <Button size="small" sx={{ ml: { sm: "auto" } }} onClick={() => nav("/reports")}>Raporları aç</Button>
    </Card>
  );
}

function TopProblem() {
  const q = useQuery({ queryKey: ["problemCandidates", "home"], queryFn: () => get<ProblemCandidate[]>("/api/problems/candidates"), retry: false });
  const c = Array.isArray(q.data) ? q.data[0] : undefined;
  if (!c) return null;
  return (
    <Section title="Aynı sorun tekrar ediyor" action={<Button size="small" component={RouterLink} to="/problems">İncele</Button>} dense>
      <Typography sx={{ fontWeight: 700 }}>{c.title}</Typography>
      <Typography variant="body2" color="text.secondary">{c.count} talep, {c.people} kişi. {trendText(c)}.</Typography>
    </Section>
  );
}

function MyWork() {
  const { user } = useAuth();
  const q = useQuery({
    queryKey: ["myItems"],
    queryFn: async () => {
      const projects = await get<Project[]>("/api/projects");
      const lists = await Promise.all(projects.map((p) => get<WorkItem[]>(`/api/projects/${p.key}/items`, { assigneeId: user!.id }).then((r) => r.map((w) => ({ ...w, projectKey: p.key })))));
      return lists.flat().filter((w) => w.status !== "done");
    },
  });
  if (!q.data?.length) return null;
  return (
    <Section title="Projelerdeki işleriniz" action={<Button size="small" component={RouterLink} to="/projects">Projeler</Button>} dense>
      <Rows>{q.data.slice(0, 6).map((w) => (
        <Row key={w.id} to={`/projects/${w.projectKey}?item=${w.key}`}>
          <WorkTypeIcon type={w.type} />
          <Box sx={{ flex: 1, minWidth: 0 }}><Typography variant="body2" noWrap sx={{ fontWeight: 600 }}>{w.title}</Typography><Typography variant="caption" color="text.secondary">{w.key} · {statusLabel(w.status)}</Typography></Box>
        </Row>
      ))}</Rows>
    </Section>
  );
}
