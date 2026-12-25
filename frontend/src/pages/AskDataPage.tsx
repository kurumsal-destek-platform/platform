import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useMutation } from "@tanstack/react-query";
import {
  Alert, Box, Button, Card, CardContent, Chip, LinearProgress, Skeleton, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography,
} from "@mui/material";
import SearchIcon from "@mui/icons-material/ManageSearch";
import AutoIcon from "@mui/icons-material/AutoAwesome";
import { HBars, StatCard } from "../components/charts";
import { useAuth } from "../auth";
import { api, errorMessage, formatMetric, groupLabel, isSupportRole, METRIC_LABELS, PRIORITIES, TICKET_STATUSES, type AskDataResult } from "../api";

const SUPPORT_EXAMPLES = ["Geçen ay muhasebede SLA'yı aşan talepler", "Bu ay kategoriye göre kaç talep geldi", "Son 30 günde departmana göre ortalama çözüm süresi", "Atanmamış kritik talepler"];
const MY_EXAMPLES = ["Bu yıl açtığım talepler", "Açık taleplerim", "Son 90 gün kategoriye göre taleplerim"];

// Cümleyle arama: cümle filtreye çevrilir, "şöyle anladım" etiketleri gösterilir; sonuç sayıları veritabanından gelir
export default function AskDataPage() {
  const { user } = useAuth();
  const nav = useNavigate();
  const [text, setText] = useState("");
  const summary = useMutation({
    mutationFn: async (r: AskDataResult) => (await api.post<{ summary: string | null; mode: string | null }>("/api/ask-data/summary", {
      chips: r.chips, total: r.total, metric: r.filter.metric, value: r.value, groupBy: r.filter.groupBy, groups: r.groups ?? [],
    }, { timeout: 60000 })).data,
  });
  const ask = useMutation({
    mutationFn: async (question: string) => (await api.post<AskDataResult>("/api/ask-data", { question }, { timeout: 30000 })).data,
    onSuccess: (r) => { if (r.understood && r.total > 0) summary.mutate(r); },
  });
  const run = (q: string) => { setText(q); summary.reset(); ask.mutate(q); };
  const r = ask.data;
  const metric = r?.filter.metric ?? "count";

  return (
    <Box>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
        <SearchIcon color="primary" />
        <Typography variant="h5" sx={{ fontWeight: 700 }}>Cümleyle arama</Typography>
      </Stack>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        Aradığınızı normal bir cümleyle yazın. {isSupportRole(user?.role) ? "Dönem, departman, kişi, kategori ve gruplama kullanabilirsiniz." : "Yalnızca kendi talepleriniz aranır."}
      </Typography>

      <Stack component="form" direction={{ xs: "column", sm: "row" }} spacing={1} onSubmit={(e) => { e.preventDefault(); if (text.trim().length >= 3) run(text.trim()); }}>
        <TextField fullWidth size="small" label="Sorunuz" value={text} onChange={(e) => setText(e.target.value)} slotProps={{ htmlInput: { maxLength: 300 } }} />
        <Button type="submit" variant="contained" disabled={ask.isPending || text.trim().length < 3}>Ara</Button>
      </Stack>
      <Stack direction="row" spacing={1} sx={{ my: 1.5, flexWrap: "wrap", rowGap: 1 }}>
        {(isSupportRole(user?.role) ? SUPPORT_EXAMPLES : MY_EXAMPLES).map((x) => <Chip key={x} size="small" variant="outlined" label={x} onClick={() => run(x)} />)}
      </Stack>

      {ask.isPending && <LinearProgress />}
      {ask.error && <Alert severity="error">{errorMessage(ask.error)}</Alert>}
      {r && !ask.isPending && !r.understood && <Alert severity="warning">Anlayamadım, farklı yazar mısınız? Örnek: "{SUPPORT_EXAMPLES[1]}"</Alert>}
      {r && !ask.isPending && r.understood && (
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
            <Typography variant="body2" color="text.secondary">Şöyle anladım:</Typography>
            {r.chips.map((c) => <Chip key={c} size="small" color="primary" variant="outlined" label={c} />)}
            {r.chips.length === 0 && <Chip size="small" variant="outlined" label="Tüm talepler" />}
          </Stack>
          {r.ignored.length > 0 && <Alert severity="info">Şu kelimeleri dikkate almadım: <b>{r.ignored.join(", ")}</b></Alert>}

          <Box sx={{ display: "grid", gap: 2, gridTemplateColumns: "repeat(auto-fit, minmax(170px, 1fr))", maxWidth: 520 }}>
            <StatCard label="Talep" value={r.total.toLocaleString("tr-TR")} />
            {metric !== "count" && <StatCard label={METRIC_LABELS[metric]} value={formatMetric(metric, r.value)} />}
          </Box>

          {summary.isPending && <Skeleton variant="rounded" height={48} />}
          {summary.data?.summary && <Alert severity="info" icon={<AutoIcon />}>{summary.data.summary}</Alert>}

          {r.groups && r.groups.length > 0 && (
            <Card variant="outlined"><CardContent>
              <HBars labelWidth={150} format={(v) => formatMetric(metric, v)}
                rows={r.groups.slice(0, 20).map((g) => ({ label: groupLabel(r.filter.groupBy, g.key), value: g.value ?? 0, note: metric === "count" ? undefined : `${g.count} talep` }))} />
              {r.groups.length > 20 && <Typography variant="caption" color="text.secondary">İlk 20 grup gösteriliyor ({r.groups.length} grup).</Typography>}
            </CardContent></Card>
          )}

          {r.tickets.length > 0 ? (
            <Card variant="outlined" sx={{ overflowX: "auto" }}>
              <Table size="small">
                <TableHead><TableRow><TableCell>Talep</TableCell><TableCell>Durum</TableCell><TableCell>Öncelik</TableCell><TableCell>Kategori</TableCell><TableCell>Açan</TableCell><TableCell>Tarih</TableCell></TableRow></TableHead>
                <TableBody>
                  {r.tickets.map((t) => (
                    <TableRow key={t.id} hover tabIndex={0} sx={{ cursor: "pointer" }}
                      onClick={() => nav(`/tickets?${isSupportRole(user?.role) ? "tab=all&" : ""}open=${t.id}`)}
                      onKeyDown={(e) => { if (e.key === "Enter") nav(`/tickets?${isSupportRole(user?.role) ? "tab=all&" : ""}open=${t.id}`); }}>
                      <TableCell>{t.title}</TableCell><TableCell>{TICKET_STATUSES[t.status] ?? t.status}</TableCell>
                      <TableCell>{PRIORITIES[t.priority] ?? t.priority}</TableCell><TableCell>{t.category}</TableCell>
                      <TableCell>{t.reporterName}</TableCell><TableCell>{new Date(t.createdAt).toLocaleDateString("tr-TR")}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
              {r.total > r.tickets.length && <Typography variant="caption" color="text.secondary" sx={{ p: 1, display: "block" }}>En yeni {r.tickets.length} talep gösteriliyor.</Typography>}
            </Card>
          ) : <Alert severity="info">Bu koşullara uyan talep yok.</Alert>}
        </Stack>
      )}
    </Box>
  );
}
