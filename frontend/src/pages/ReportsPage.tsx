import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query";
import { Alert, Box, Button, Card, LinearProgress, MenuItem, Skeleton, Stack, Tab, Tabs, TextField, Typography } from "@mui/material";
import DownloadIcon from "@mui/icons-material/FileDownloadOutlined";
import { useAuth } from "../auth";
import { api, CATEGORIES, downloadFile, isManagerRole, type ReportInfo, type ReportT } from "../api";
import { formatCell, isNumeric, measures, rangeOf, RANGES } from "../reports";
import { BarLine, HBars, StatCard } from "../components/charts";
import VirtualTable from "../components/VirtualTable";
import { EmptyState, ErrorState, PageHeader, Section } from "../components/ui";

const ORDER = ["volume", "sla", "categories", "departments", "agents", "tickets"];

export default function ReportsPage() {
  const { user } = useAuth();
  const allowed = isManagerRole(user?.role);
  const [p, setP] = useSearchParams();
  const kind = ORDER.includes(p.get("rapor") ?? "") ? p.get("rapor")! : "volume";
  const range = p.get("donem") ?? "30";
  const [from, to] = range === "ozel" ? [p.get("from") ?? rangeOf("30")[0], p.get("to") ?? rangeOf("30")[1]] : rangeOf(range);
  const department = p.get("departman") ?? "", category = p.get("kategori") ?? "";
  const set = (patch: Record<string, string>) => setP((old) => { const n = new URLSearchParams(old); for (const [k, v] of Object.entries(patch)) { if (v) n.set(k, v); else n.delete(k); } return n; }, { replace: true });

  const list = useQuery({ queryKey: ["reports"], enabled: allowed, staleTime: Infinity, queryFn: async () => (await api.get<ReportInfo[]>("/api/reports")).data });
  const depts = useQuery({ queryKey: ["departments"], enabled: allowed, queryFn: async () => (await api.get<string[]>("/api/users/departments")).data });
  const params = { from, to, department: department || undefined, category: category || undefined };
  const badRange = from > to;
  const q = useQuery({
    queryKey: ["report", kind, params], enabled: allowed && !badRange, placeholderData: keepPreviousData,
    queryFn: async () => ({ kind, r: (await api.get<ReportT>(`/api/reports/${kind}`, { params })).data }),
  });
  const xlsx = useMutation({
    mutationFn: async () => {
      const s = new URLSearchParams({ format: "xlsx", from, to });
      if (department) s.set("department", department);
      if (category) s.set("category", category);
      return downloadFile(`/api/reports/${kind}?${s}`, `${kind}.xlsx`);
    },
  });
  if (!allowed) return <Alert severity="info">Raporları yöneticiler görebilir.</Alert>;
  const d = q.data;

  return (
    <Box>
      <PageHeader title="Raporlar" description={list.data?.find((r) => r.key === kind)?.description ?? "Destek hizmetinin sayıları."}
        actions={<Button variant="contained" startIcon={<DownloadIcon />} disabled={xlsx.isPending || badRange} onClick={() => xlsx.mutate()}>{xlsx.isPending ? "Hazırlanıyor…" : "Excel olarak indir"}</Button>} />
      <Tabs value={kind} onChange={(_, v) => set({ rapor: v })} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2, borderBottom: 1, borderColor: "divider" }}>
        {ORDER.map((k) => <Tab key={k} value={k} label={list.data?.find((r) => r.key === k)?.title ?? "…"} />)}
      </Tabs>
      <Stack direction="row" role="group" aria-label="Rapor süzgeçleri" sx={{ gap: 1.25, mb: 2, flexWrap: "wrap", "& > .MuiTextField-root": { flex: { xs: "1 1 140px", sm: "0 0 170px" } } }}>
        <TextField select size="small" label="Dönem" value={range} onChange={(e) => set(e.target.value === "ozel" ? { donem: "ozel", from, to } : { donem: e.target.value, from: "", to: "" })}>
          {RANGES.map((r) => <MenuItem key={r.key} value={r.key}>{r.label}</MenuItem>)}<MenuItem value="ozel">Tarih seç</MenuItem>
        </TextField>
        {range === "ozel" && <TextField type="date" size="small" label="Başlangıç" value={from} error={badRange} onChange={(e) => e.target.value && set({ from: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} />}
        {range === "ozel" && <TextField type="date" size="small" label="Bitiş" value={to} error={badRange} helperText={badRange ? "Başlangıçtan önce olamaz" : undefined} onChange={(e) => e.target.value && set({ to: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} />}
        <TextField select size="small" label="Departman" value={department} onChange={(e) => set({ departman: e.target.value })} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">Tümü</MenuItem>{(depts.data ?? (department ? [department] : [])).map((x) => <MenuItem key={x} value={x}>{x}</MenuItem>)}
        </TextField>
        <TextField select size="small" label="Kategori" value={category} onChange={(e) => set({ kategori: e.target.value })} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">Tümü</MenuItem>{CATEGORIES.map((x) => <MenuItem key={x} value={x}>{x}</MenuItem>)}
        </TextField>
      </Stack>
      <ErrorState error={q.error ?? xlsx.error} onRetry={q.error ? () => q.refetch() : undefined} sx={{ mb: 2 }} />
      <Box sx={{ height: 4, mb: 1 }}>{q.isFetching && d && <LinearProgress aria-label="Rapor yenileniyor" />}</Box>
      {q.isLoading && <Stack spacing={2} role="status" aria-label="Rapor hazırlanıyor"><Skeleton variant="rounded" height={260} /><Skeleton variant="rounded" height={320} /></Stack>}
      {d && <Box sx={{ opacity: q.isPlaceholderData ? 0.5 : 1, transition: "opacity .15s" }}><Report key={d.kind} kind={d.kind} r={d.r} /></Box>}
    </Box>
  );
}

function Report({ kind, r }: { kind: string; r: ReportT }) {
  const ms = measures(r);
  const [m, setM] = useState(ms[0]?.i ?? 1);
  if (!r.rows.length) return <Card><EmptyState title="Bu dönemde kayıt yok" body="Tarih aralığını genişletin ya da süzgeçleri kaldırın." /></Card>;
  const col = r.columns[m];
  const sum = (i: number) => r.rows.reduce((a, x) => a + Number(x[i] ?? 0), 0);
  return (
    <Stack spacing={2}>
      {kind === "volume" ? (<>
        <Box sx={{ display: "grid", gap: 1.5, gridTemplateColumns: "repeat(auto-fit, minmax(150px, 1fr))", maxWidth: 560 }}>
          <StatCard label="Açılan" value={sum(1).toLocaleString("tr-TR")} />
          <StatCard label="Çözülen" value={sum(2).toLocaleString("tr-TR")} />
          <StatCard label="Fark" value={(sum(1) - sum(2)).toLocaleString("tr-TR", { signDisplay: "exceptZero" })} sub={sum(1) > sum(2) ? "kuyruk büyüdü" : "kuyruk küçüldü ya da aynı"} />
        </Box>
        <Section title={`${r.columns[0].label === "Hafta" ? "Haftalık" : "Günlük"} açılan ve çözülen talep`} hint={r.period}>
          <BarLine height={260} labels={r.rows.map((x) => formatCell(x[0], r.columns[0].type))} bars={r.rows.map((x) => Number(x[1]))} line={r.rows.map((x) => Number(x[2]))} barLabel={r.columns[1].label} lineLabel={r.columns[2].label} />
        </Section>
      </>) : kind !== "tickets" && col && (
        <Section title={`${r.columns[0].label} bazında ${col.label.toLocaleLowerCase("tr-TR").replace("sla", "SLA")}`} hint={r.period}
          action={<TextField select size="small" label="Ölçü" value={m} onChange={(e) => setM(Number(e.target.value))} sx={{ minWidth: 150 }}>{ms.map((c) => <MenuItem key={c.i} value={c.i}>{c.label}</MenuItem>)}</TextField>}>
          <HBars labelWidth={150} max={col.type === "percent" ? 1 : undefined} format={(v) => formatCell(v, col.type)}
            rows={r.rows.filter((x) => x[m] !== null && x[0] !== "Toplam").sort((a, b) => Number(b[m]) - Number(a[m])).map((x) => ({ key: String(x[0]), label: String(x[0]), value: Number(x[m]) }))} />
        </Section>
      )}
      <Card component="section" aria-label="Rapor tablosu">
        <Typography variant="body2" color="text.secondary" sx={{ px: 2, pt: 1.75 }}>
          {r.rows.length < r.total ? `İlk ${r.rows.length.toLocaleString("tr-TR")} satır gösteriliyor; tamamı (${r.total.toLocaleString("tr-TR")}) Excel dosyasında.` : `${r.total.toLocaleString("tr-TR")} satır · ${r.period}`}
        </Typography>
        <VirtualTable<ReportT["rows"][number]> label="Rapor tablosu" rows={r.rows} rowKey={(x, i) => `${x[0]}-${i}`} minWidth={r.columns.length * (kind === "tickets" ? 118 : 88)}
          columns={r.columns.map((c, i) => ({ label: c.label, width: kind === "tickets" ? (i === 1 ? "minmax(220px,2.4fr)" : "minmax(84px,1fr)") : i === 0 ? "minmax(120px,1.5fr)" : "minmax(68px,1fr)", align: isNumeric(c.type) ? "right" : "left", cell: (x) => <span title={c.type === "text" ? String(x[i] ?? "") : undefined}>{formatCell(x[i], c.type)}</span> }))} />
      </Card>
    </Stack>
  );
}
