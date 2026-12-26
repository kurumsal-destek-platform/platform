import { useDeferredValue, useState } from "react";
import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query";
import { Alert, Box, Button, Card, Chip, InputAdornment, Stack, Tab, Tabs, TextField, ToggleButton, ToggleButtonGroup, Typography } from "@mui/material";
import OkIcon from "@mui/icons-material/CheckCircleRounded";
import WarnIcon from "@mui/icons-material/WarningRounded";
import DownIcon from "@mui/icons-material/ErrorRounded";
import RefreshIcon from "@mui/icons-material/Refresh";
import SearchIcon from "@mui/icons-material/Search";
import DownloadIcon from "@mui/icons-material/FileDownloadOutlined";
import { useSearchParams } from "react-router-dom";
import { api } from "../api";
import { StatCard } from "../components/charts";
import VirtualTable from "../components/VirtualTable";
import { EmptyState, ErrorState, ListSkeleton, PageHeader, PageSkeleton, Section } from "../components/ui";

type St = "ok" | "warn" | "down";
interface StatusT {
  overall: St; uptimeMinutes: number; version?: string; environment: string;
  checks: { key: string; name: string; status: St; detail: string; ms?: number | null }[];
  counts: { users: number; tickets: number; articles: number; auditLast24h: number };
}
interface AuditT { id: string; seq?: number; at: string; userName: string; action: string; method: string; path: string; statusCode: number; ip?: string }

const ICON: Record<St, React.ReactNode> = { ok: <OkIcon color="success" titleAccess="Çalışıyor" />, warn: <WarnIcon color="warning" titleAccess="Yedek modda" />, down: <DownIcon color="error" titleAccess="Çalışmıyor" /> };
const SUMMARY: Record<St, { sev: "success" | "warning" | "error"; text: string }> = {
  ok: { sev: "success", text: "Tüm bileşenler çalışıyor." },
  warn: { sev: "warning", text: "Sistem çalışıyor; bazı bileşenler yedek modda." },
  down: { sev: "error", text: "Bir veya daha fazla bileşen çalışmıyor." },
};

export default function SystemPage() {
  const [params, setParams] = useSearchParams();
  const tab = params.get("tab") === "audit" ? 1 : 0;
  return (
    <Box>
      <PageHeader title="Sistem ve denetim" description="Bileşenlerin durumu, veri yalıtımı ve değiştirilemez denetim kaydı." />
      <Tabs value={tab} onChange={(_, v) => setParams(v ? { tab: "audit" } : {}, { replace: true })} sx={{ mb: 3, borderBottom: 1, borderColor: "divider" }}>
        <Tab label="Durum" />
        <Tab label="Denetim kaydı" />
      </Tabs>
      {tab === 0 ? <Status /> : <Audit />}
    </Box>
  );
}

function Status() {
  const q = useQuery({
    queryKey: ["systemStatus"], refetchInterval: 30000,
    queryFn: async () => (await api.get<StatusT>("/api/system/status", { timeout: 30000 })).data,
  });
  if (q.isLoading) return <PageSkeleton />;
  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />;
  const d = q.data!;
  const up = d.uptimeMinutes < 60 ? `${d.uptimeMinutes} dk` : d.uptimeMinutes < 1440 ? `${Math.floor(d.uptimeMinutes / 60)} sa` : `${Math.floor(d.uptimeMinutes / 1440)} gün`;
  return (
    <Stack spacing={2} sx={{ maxWidth: 900 }}>
      <Alert severity={SUMMARY[d.overall].sev} action={<Button color="inherit" size="small" startIcon={<RefreshIcon />} onClick={() => q.refetch()}>Yenile</Button>}>
        {SUMMARY[d.overall].text} <Typography component="span" variant="caption">· ortam: {d.environment} · çalışma süresi: {up}</Typography>
      </Alert>
      <Card>
        {d.checks.map((c, i) => (
          <Stack key={c.key} direction="row" spacing={2} sx={{ alignItems: "center", px: 2, py: 1.5, borderTop: i ? 1 : 0, borderColor: "divider" }}>
            {ICON[c.status]}
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <Typography variant="body2" sx={{ fontWeight: 600 }}>{c.name}</Typography>
              <Typography variant="caption" color="text.secondary">{c.detail}</Typography>
            </Box>
            {c.ms != null && <Chip size="small" variant="outlined" label={`${c.ms} ms`} />}
          </Stack>
        ))}
      </Card>
      <Box sx={{ display: "grid", gap: 1.5, gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(4, 1fr)" } }}>
        <StatCard label="Kullanıcı" value={d.counts.users.toLocaleString("tr-TR")} />
        <StatCard label="Talep" value={d.counts.tickets.toLocaleString("tr-TR")} />
        <StatCard label="Makale" value={d.counts.articles.toLocaleString("tr-TR")} />
        <StatCard label="Denetim kaydı" value={d.counts.auditLast24h.toLocaleString("tr-TR")} sub="son 24 saat" />
      </Box>
      <Isolation />
      <Typography variant="caption" color="text.secondary">
        Yedek: veritabanı her gün otomatik yedeklenir (proje klasöründe <code>backups/</code>, son 7 gün).
      </Typography>
    </Stack>
  );
}

function Audit() {
  const [text, setText] = useState("");
  const needle = useDeferredValue(text.trim());
  const [onlySecurity, setOnlySecurity] = useState(false);
  const [days, setDays] = useState(7);
  const q = useQuery({
    placeholderData: keepPreviousData, queryKey: ["audit", needle, onlySecurity, days],
    queryFn: async () => (await api.get<AuditT[]>("/api/audit", { params: { q: needle || undefined, onlySecurity, days } })).data,
  });
  const download = async () => {
    const r = await api.get("/api/audit", { params: { q: text || undefined, onlySecurity, days, format: "csv" }, responseType: "blob" });
    const url = URL.createObjectURL(r.data as Blob);
    const a = document.createElement("a"); a.href = url; a.download = `denetim-kaydi.csv`; a.click(); URL.revokeObjectURL(url);
  };
  const color = (a: AuditT) => a.action.startsWith("YETKİSİZ") || a.action.startsWith("Giriş başarısız") || a.action.startsWith("Çok fazla") ? "error.main" : undefined;

  return (
    <Stack spacing={2}>
      <Typography variant="body2" color="text.secondary">
        Veri değiştiren her işlem ve giriş denemesi kaydedilir: kim, ne yaptı, ne zaman, nereden. Mesaj ve şifre gibi içerikler kaydedilmez.
      </Typography>
      <VerifyChain />
      <Stack direction={{ xs: "column", md: "row" }} spacing={1.5} sx={{ alignItems: { md: "center" } }}>
        <TextField size="small" placeholder="Kişi, işlem ya da adres ara…" value={text} onChange={(e) => setText(e.target.value)} sx={{ minWidth: 280 }}
          slotProps={{ htmlInput: { "aria-label": "Denetim kaydında ara" }, input: { startAdornment: <InputAdornment position="start"><SearchIcon fontSize="small" /></InputAdornment> } }} />
        <Chip label="Sadece güvenlik olayları" color={onlySecurity ? "primary" : "default"} variant={onlySecurity ? "filled" : "outlined"} onClick={() => setOnlySecurity((v) => !v)} />
        <ToggleButtonGroup size="small" exclusive aria-label="Dönem" value={days} onChange={(_, v) => v && setDays(v)}>
          <ToggleButton value={1}>24 sa</ToggleButton><ToggleButton value={7}>7 gün</ToggleButton><ToggleButton value={30}>30 gün</ToggleButton>
        </ToggleButtonGroup>
        <Box sx={{ flex: 1 }} />
        <Button startIcon={<DownloadIcon />} onClick={download}>CSV indir</Button>
      </Stack>
      <ErrorState error={q.error} onRetry={() => q.refetch()} />
      {q.isLoading && <ListSkeleton rows={8} height={40} />}
      {q.data && (
        <Card>
          {!q.data.length ? <EmptyState title="Kayıt bulunamadı" body="Aramayı ya da dönemi değiştirin." /> : (<>
            <Typography variant="body2" color="text.secondary" sx={{ px: 2, pt: 1.5 }}>{q.data.length.toLocaleString("tr-TR")} kayıt</Typography>
            <VirtualTable label="Denetim kaydı" rows={q.data} rowKey={(a) => a.id} minWidth={900} columns={[
              { label: "No", width: "64px", align: "right", cell: (a) => a.seq ?? "" },
              { label: "Zaman", width: "132px", cell: (a) => new Date(a.at).toLocaleString("tr-TR", { dateStyle: "short", timeStyle: "short" }) },
              { label: "Kişi", width: "minmax(120px,1fr)", cell: (a) => a.userName },
              { label: "İşlem", width: "minmax(200px,2fr)", cell: (a) => <Box component="span" title={a.action} sx={{ color: color(a), fontWeight: color(a) ? 700 : undefined }}>{a.action}</Box> },
              { label: "Adres", width: "minmax(180px,2fr)", cell: (a) => <Box component="span" title={a.path} sx={{ fontFamily: "ui-monospace, monospace", fontSize: 12.5 }}>{a.method} {a.path}</Box> },
              { label: "IP", width: "116px", cell: (a) => a.ip },
            ]} />
          </>)}
        </Card>
      )}
    </Stack>
  );
}

interface VerifyT { ok: boolean; message: string; headHash?: string; prunedThrough?: number; problems: unknown[] }

// Zincir doğrulaması: kayıtlardan biri sonradan değiştirilmiş ya da silinmişse ortaya çıkar
function VerifyChain() {
  const m = useMutation({ mutationFn: async () => (await api.get<VerifyT>("/api/audit/verify", { timeout: 60000 })).data });
  return (
    <Section title="Kayıtların bütünlüğü" hint="Her kayıt bir öncekine kriptografik olarak bağlıdır. Doğrulama, sonradan değiştirilen ya da silinen bir satırı bulur."
      action={<Button variant="outlined" disabled={m.isPending} onClick={() => m.mutate()}>{m.isPending ? "Doğrulanıyor…" : "Doğrula"}</Button>}>
      {(m.data || m.error) && (<>
        <ErrorState error={m.error} />
        {m.data && <Alert severity={m.data.ok ? "success" : "error"}>{m.data.message}{m.data.headHash && <Typography variant="caption" component="div" sx={{ fontFamily: "ui-monospace, monospace", overflowWrap: "anywhere" }}>Son özet: {m.data.headHash}</Typography>}</Alert>}
      </>)}
    </Section>
  );
}

function Isolation() {
  const m = useMutation({ mutationFn: async () => (await api.get<{ ok: boolean; message: string; unprotectedTables: string[] }>("/api/security/isolation", { timeout: 60000 })).data });
  return (
    <Section title="Şirket verisinin yalıtımı" hint="Veritabanına filtresiz sorgu göndererek başka bir şirketin verisinin görünmediğini şimdi sınayın."
      action={<Button variant="outlined" disabled={m.isPending} onClick={() => m.mutate()}>{m.isPending ? "Sınanıyor…" : "Şimdi sına"}</Button>}>
      {(m.data || m.error) && (<><ErrorState error={m.error} />{m.data && <Alert severity={m.data.ok ? "success" : "error"}>{m.data.message}{m.data.unprotectedTables?.length > 0 && ` Korunmayan: ${m.data.unprotectedTables.join(", ")}`}</Alert>}</>)}
    </Section>
  );
}
