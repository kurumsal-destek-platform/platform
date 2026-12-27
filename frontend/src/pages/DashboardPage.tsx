import { Link as RouterLink, useNavigate } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Box, Button, ButtonBase, LinearProgress, Stack, Typography } from "@mui/material";
import { HBars, StatCard } from "../components/charts";
import { ErrorState, PageHeader, PageSkeleton, Section } from "../components/ui";
import { api, statusLabel, TICKET_STATUSES, type Dashboard } from "../api";

// Yönetici gösterge paneli: grafik kütüphanesi olmadan, basit çubuklarla
export default function DashboardPage() {
  const nav = useNavigate();
  const q = useQuery({ queryKey: ["dashboard"], queryFn: async () => (await api.get<Dashboard>("/api/dashboard/summary")).data });

  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />;
  if (!q.data) return <PageSkeleton />;
  const d = q.data;

  return (
    <Box>
      <PageHeader title="Gösterge paneli" description="Projeler ve destek hizmetinin bugünkü durumu." actions={<Button component={RouterLink} to="/reports">Ayrıntılı raporlar</Button>} />

      {/* Üst kartlar */}
      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(5, 1fr)" }, gap: 1.5, mb: 2 }}>
        <StatCard label="Açık iş öğesi" value={d.workItems.total - (d.workItems.byStatus.find((s) => s.status === "done")?.count ?? 0)} />
        <StatCard label="Geciken" value={d.workItems.overdue} color={d.workItems.overdue ? "error.main" : undefined} />
        <StatCard label="Açık talep" value={d.tickets.open} />
        <StatCard label="Ort. çözüm süresi" value={d.tickets.avgResolutionHours == null ? "—" : `${d.tickets.avgResolutionHours.toLocaleString("tr-TR", { maximumFractionDigits: 1 })} sa`} />
        <StatCard label="Talep açmadan çözülen" value={`%${d.selfService.deflectionRate}`} 
          sub={`${d.selfService.solvedWithoutTicket} kişi bilgi bankasıyla çözdü`} />
      </Box>

      <Box sx={{ display: "grid", gap: 2, gridTemplateColumns: { xs: "minmax(0,1fr)", lg: "repeat(3, minmax(0,1fr))" }, mb: 2, alignItems: "start" }}>
        <Section title="İş öğeleri, duruma göre">
          <Rows rows={d.workItems.byStatus.map((s) => ({ label: statusLabel(s.status), value: s.count }))} />
        </Section>
        <Section title="Talepler, duruma göre">
          <Rows rows={d.tickets.byStatus.map((s) => ({ label: TICKET_STATUSES[s.status] ?? s.status, value: s.count }))} />
        </Section>
        <Section title="Talepler, kategoriye göre">
          <Rows rows={d.tickets.byCategory.map((c) => ({ label: c.category, value: c.count }))} />
        </Section>
      </Box>

      <Box sx={{ display: "grid", gap: 2, gridTemplateColumns: { xs: "minmax(0,1fr)", lg: "repeat(2, minmax(0,1fr))" }, alignItems: "start" }}>
        <Section title="Projeler ve aktif sprintler">
          {d.projects.map((p) => {
            const sp = p.activeSprint;
            const pct = sp && sp.points ? Math.round((100 * sp.donePoints) / sp.points) : p.total ? Math.round((100 * p.done) / p.total) : 0;
            return (
              <ButtonBase key={p.key} onClick={() => nav(`/projects/${p.key}`)} sx={{ display: "block", width: "100%", textAlign: "left", mb: 1, p: 1, mx: -1, borderRadius: 2, "&:hover": { bgcolor: "action.hover" } }}>
                <Stack direction="row" sx={{ mb: 0.5 }}>
                  <Typography variant="body2" sx={{ flex: 1 }}><b>{p.key}</b> · {p.name}</Typography>
                  <Typography variant="body2" color="text.secondary">%{pct}</Typography>
                </Stack>
                <LinearProgress variant="determinate" aria-label={`${p.name}: yüzde ${pct}`} value={pct} sx={{ height: 8, borderRadius: 4 }} />
                <Typography variant="caption" color="text.secondary">
                  {sp
                    ? `${sp.name}: ${sp.donePoints}/${sp.points} puan · bitiş ${new Date(sp.endDate).toLocaleDateString("tr-TR")}`
                    : `Aktif sprint yok · ${p.done}/${p.total} iş tamamlandı`}
                </Typography>
              </ButtonBase>
            );
          })}
        </Section>
        <Section title="Kişi başı açık iş">
          {d.workItems.unassigned > 0 && (
            <Typography variant="body2" color="warning.main" sx={{ mb: 1 }}>{d.workItems.unassigned} iş kimseye atanmamış</Typography>
          )}
          <Rows rows={d.workItems.byAssignee.map((a) => ({ label: a.name, value: a.open, note: `${a.points} puan` }))} />
        </Section>
      </Box>
    </Box>
  );
}

function Rows({ rows }: { rows: { label: string; value: number; note?: string }[] }) {
  if (!rows.length) return <Typography variant="body2" color="text.secondary">Henüz veri yok.</Typography>;
  return <HBars labelWidth={120} rows={rows} />;
}
