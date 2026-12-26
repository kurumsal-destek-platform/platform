import { useEffect, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import {
  Alert, Box, Button, ButtonBase, Card, Chip, InputAdornment, LinearProgress, ListSubheader, Menu, MenuItem, Skeleton, Stack, TextField, Typography,
} from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import AddIcon from "@mui/icons-material/Add";
import DownIcon from "@mui/icons-material/KeyboardArrowDown";
import CloseIcon from "@mui/icons-material/Close";
import AutoIcon from "@mui/icons-material/AutoAwesome";
import { useAuth } from "../auth";
import { api, CATEGORIES, formatMetric, groupLabel, isSupportRole, METRIC_LABELS, PRIORITIES, TICKET_STATUSES, type AskDataResult } from "../api";
import { chipsOf, DATE_OPTIONS, filterFromResult, GROUP_OPTIONS, isEmptyFilter, METRIC_OPTIONS, PRIORITY_OPTIONS, sentenceOf, STATUS_OPTIONS, withoutChip, type AskFilter, type ChipKind } from "../askdata";
import { ticketLink } from "../tickets";
import { Columns, HBars, StatCard } from "../components/charts";
import VirtualTable from "../components/VirtualTable";
import { EmptyState, ErrorState, PageHeader, Section } from "../components/ui";

const SUPPORT_EXAMPLES = ["Geçen ay muhasebede SLA'yı aşan talepler", "Bu ay kategoriye göre kaç talep geldi", "Son 30 günde departmana göre ortalama çözüm süresi", "Atanmamış kritik talepler"];
const MY_EXAMPLES = ["Bu yıl açtığım talepler", "Açık taleplerim", "Son 90 gün kategoriye göre taleplerim"];
const NAMES: Record<ChipKind, string> = { date: "Tarih", department: "Departman", category: "Kategori", status: "Durum", priority: "Öncelik", sla: "SLA", unassigned: "Atanmamış", assignee: "Atanan", reporter: "Talep eden", groupBy: "Dağılım", metric: "Ölçü" };

// Cümleyle arama: cümle filtreye çevrilir, kullanıcı anlaşılan filtreyi etiketlerden düzeltebilir; sayılar veritabanından gelir
export default function AskDataPage() {
  const { user } = useAuth();
  const nav = useNavigate();
  const support = isSupportRole(user?.role);
  const [params, setParams] = useSearchParams();
  const question = params.get("q") ?? "";
  const [text, setText] = useState(question);
  useEffect(() => setText(question), [question]);
  const run = (q: string) => setParams(q ? { q } : {});

  const ask = useQuery({
    queryKey: ["askData", question], enabled: question.length >= 3, placeholderData: keepPreviousData, retry: false, staleTime: 60_000,
    queryFn: async () => (await api.post<AskDataResult>("/api/ask-data", { question }, { timeout: 30000 })).data,
  });
  const r = question ? ask.data : undefined;
  const fresh = !!r && !ask.isPlaceholderData;
  const summary = useQuery({
    queryKey: ["askDataSummary", question], enabled: fresh && r!.understood && r!.total > 0, retry: false, staleTime: 60_000,
    queryFn: async () => (await api.post<{ summary: string | null; mode: string | null }>("/api/ask-data/summary", {
      chips: r!.chips, total: r!.total, metric: r!.filter.metric, value: r!.value, groupBy: r!.filter.groupBy, groups: r!.groups ?? [],
    }, { timeout: 60000 })).data,
  });
  const metric = r?.filter.metric ?? "count";
  const timeline = r && ["day", "week", "month"].includes(r.filter.groupBy ?? "");

  return (
    <Box>
      <PageHeader title="Cümleyle arama" description={support ? "Aradığınızı bir meslektaşınıza sorar gibi yazın. Dönem, departman, kişi, kategori ve dağılım kullanabilirsiniz." : "Taleplerinizi normal bir cümleyle arayın. Yalnızca kendi talepleriniz görünür."} />
      <Box component="form" role="search" onSubmit={(e) => { e.preventDefault(); if (text.trim().length >= 3) run(text.trim()); }}>
        <TextField fullWidth value={text} onChange={(e) => setText(e.target.value)} autoFocus={!question} placeholder={support ? SUPPORT_EXAMPLES[0] : MY_EXAMPLES[0]}
          slotProps={{ htmlInput: { maxLength: 300, "aria-label": "Sorunuz" }, input: { sx: { bgcolor: "background.paper", height: 56, borderRadius: 3 }, startAdornment: <InputAdornment position="start"><SearchIcon /></InputAdornment>, endAdornment: <Button type="submit" variant="contained" disabled={text.trim().length < 3}>Ara</Button> } }} />
      </Box>
      {!question && (
        <Box sx={{ mt: 3 }}>
          <Typography variant="body2" sx={{ fontWeight: 600, mb: 1 }}>Bunları deneyebilirsiniz</Typography>
          <Stack sx={{ alignItems: "flex-start", gap: 0.5 }}>
            {(support ? SUPPORT_EXAMPLES : MY_EXAMPLES).map((x) => <Button key={x} onClick={() => run(x)} startIcon={<SearchIcon />} sx={{ textAlign: "left" }}>{x}</Button>)}
          </Stack>
        </Box>
      )}
      <Box sx={{ height: 4, my: 1.5 }}>{ask.isFetching && <LinearProgress aria-label="Aranıyor" />}</Box>
      <ErrorState error={ask.error} onRetry={() => ask.refetch()} />
      {question && ask.isLoading && <Skeleton variant="rounded" height={220} />}
      {r && !ask.error && (
        <Stack spacing={2} sx={{ opacity: fresh ? 1 : 0.5, transition: "opacity .15s" }}>
          {r.understood ? <FilterChips r={r} support={support} onChange={(f) => run(sentenceOf(f))} />
            : <Card><EmptyState title="Bu cümleyi anlayamadım" body="Bir dönem, kategori, departman ya da durum ekleyerek yeniden yazın." action={<Button variant="outlined" onClick={() => run(support ? SUPPORT_EXAMPLES[1] : MY_EXAMPLES[1])}>Örnek bir arama yap</Button>} /></Card>}
          {r.understood && (<>
            {r.ignored.length > 0 && <Alert severity="info">Şu kelimeleri dikkate almadım: <b>{r.ignored.join(", ")}</b></Alert>}
            {r.total === 0 ? <Card><EmptyState title="Bu koşullara uyan talep yok" body="Yukarıdaki etiketlerden birini kaldırın ya da dönemi genişletin." /></Card> : (<>
              <Box sx={{ display: "grid", gap: 2, gridTemplateColumns: { xs: "minmax(0,1fr)", md: r.groups?.length ? "220px minmax(0,1fr)" : "220px minmax(0,560px)" }, alignItems: "start" }}>
                <Stack spacing={1.5}>
                  <StatCard label="Bulunan talep" value={r.total.toLocaleString("tr-TR")} />
                  {metric !== "count" && <StatCard label={METRIC_LABELS[metric]} value={formatMetric(metric, r.value)} />}
                </Stack>
                {r.groups && r.groups.length > 0 ? (
                  <Section title={`${GROUP_OPTIONS[r.filter.groupBy ?? ""] ?? "Dağılım"}: ${METRIC_LABELS[metric].toLocaleLowerCase("tr-TR")}`} dense>
                    {timeline
                      ? <Columns label={METRIC_LABELS[metric]} labels={r.groups.map((g) => groupLabel(r.filter.groupBy, g.key))} values={r.groups.map((g) => g.value)} />
                      : <HBars labelWidth={150} format={(v) => formatMetric(metric, v)} rows={r.groups.slice(0, 12).map((g) => ({ key: g.key, label: groupLabel(r.filter.groupBy, g.key), value: g.value ?? 0, note: metric === "count" ? undefined : `${g.count} talep` }))} />}
                    {!timeline && r.groups.length > 12 && <Typography variant="caption" color="text.secondary">En büyük 12 grup gösteriliyor ({r.groups.length} grup).</Typography>}
                  </Section>
                ) : <Summary loading={summary.isLoading} text={summary.data?.summary} />}
              </Box>
              {!!r.groups?.length && <Summary loading={summary.isLoading} text={summary.data?.summary} />}
              {r.tickets.length > 0 && (
                <Card component="section" aria-label="Bulunan talepler">
                  <VirtualTable label="Bulunan talepler" rows={r.tickets} rowKey={(t) => t.id} minWidth={820} maxHeight={520} columns={[
                    { label: "Talep", width: "minmax(240px,2.4fr)", cell: (t) => <ButtonBase onClick={() => nav(ticketLink(t.id, support))} sx={{ font: "inherit", fontWeight: 600, maxWidth: "100%", borderRadius: 1, "&:hover": { textDecoration: "underline" } }}><Box component="span" sx={{ overflow: "hidden", textOverflow: "ellipsis" }}>{t.title}</Box></ButtonBase> },
                    { label: "Durum", width: "minmax(110px,1fr)", cell: (t) => TICKET_STATUSES[t.status] ?? t.status },
                    { label: "Öncelik", width: "80px", cell: (t) => PRIORITIES[t.priority] ?? t.priority },
                    { label: "Kategori", width: "minmax(110px,1fr)", cell: (t) => t.category },
                    { label: "Açan", width: "minmax(110px,1fr)", cell: (t) => t.reporterName },
                    { label: "Tarih", width: "96px", cell: (t) => new Date(t.createdAt).toLocaleDateString("tr-TR") },
                  ]} />
                  {r.total > r.tickets.length && <Typography variant="body2" color="text.secondary" sx={{ px: 2, py: 1.25 }}>En yeni {r.tickets.length} talep gösteriliyor. Hepsi için dönemi daraltın ya da Raporlar'dan Excel alın.</Typography>}
                </Card>
              )}
            </>)}
          </>)}
        </Stack>
      )}
    </Box>
  );
}

function Summary({ loading, text }: { loading: boolean; text?: string | null }) {
  if (loading) return <Skeleton variant="rounded" height={84} />;
  if (!text) return null;
  return <Alert severity="info" icon={<AutoIcon />}>{text}</Alert>;
}

type Option = { value: string; label: string };
const opts = (o: Record<string, string>): Option[] => Object.entries(o).map(([value, label]) => ({ value, label }));

// "Şöyle anladım" etiketleri: tıklanınca değer değişir, çarpıyla kalkar, "Koşul ekle" ile yenisi eklenir
function FilterChips({ r, support, onChange }: { r: AskDataResult; support: boolean; onChange: (f: AskFilter) => void }) {
  const f = filterFromResult(r);
  const chips = chipsOf(f);
  const [menu, setMenu] = useState<{ el: HTMLElement; kind: ChipKind | "add" } | null>(null);
  const depts = useQuery({ queryKey: ["departments"], enabled: support, queryFn: async () => (await api.get<string[]>("/api/users/departments")).data });
  const options: Partial<Record<ChipKind, Option[]>> = {
    date: DATE_OPTIONS.map((x) => ({ value: x, label: x })), status: opts(STATUS_OPTIONS), priority: opts(PRIORITY_OPTIONS), category: CATEGORIES.map((x) => ({ value: x, label: x })),
    ...(support && { department: (depts.data ?? []).map((x) => ({ value: x, label: x })) }), groupBy: opts(GROUP_OPTIONS), metric: opts(METRIC_OPTIONS),
  };
  const pick = (kind: ChipKind, value: string) => {
    setMenu(null);
    onChange({ ...f, [kind]: kind === "category" || kind === "department" ? [value] : kind === "metric" && value === "count" ? undefined : value });
  };
  const missing = (Object.keys(options) as ChipKind[]).filter((k) => !chips.some((c) => c.kind === k));
  const list = menu && menu.kind !== "add" ? options[menu.kind] : undefined;
  return (
    <Stack direction="row" role="group" aria-label="Anlaşılan koşullar" sx={{ gap: 1, flexWrap: "wrap", alignItems: "center" }}>
      <Typography variant="body2" color="text.secondary">Şöyle anladım:</Typography>
      {isEmptyFilter(f) && <Typography variant="body2" sx={{ fontWeight: 600 }}>Tüm talepler</Typography>}
      {chips.map((c) => {
        const editable = !!options[c.kind];
        return (
          <Box key={c.kind} sx={{ display: "inline-flex", border: 1, borderColor: "primary.main", borderRadius: 5, bgcolor: "background.paper", overflow: "hidden", "& button": { font: "inherit", fontSize: 14, minHeight: 34 } }}>
            <ButtonBase disabled={!editable} onClick={(e) => setMenu({ el: e.currentTarget, kind: c.kind })} aria-haspopup={editable ? "menu" : undefined} aria-label={`${c.label}: ${c.value}${editable ? ", değiştir" : ""}`} sx={{ pl: 1.5, pr: editable ? 0.5 : 1, gap: 0.5 }}>
              <Box component="span" sx={{ color: "text.secondary" }}>{c.label}:</Box><b>{c.value}</b>{editable && <DownIcon sx={{ fontSize: 16 }} />}
            </ButtonBase>
            <ButtonBase onClick={() => onChange(withoutChip(f, c.kind))} aria-label={`${c.label} koşulunu kaldır`} sx={{ px: 0.75, borderLeft: 1, borderColor: "divider" }}><CloseIcon sx={{ fontSize: 15 }} /></ButtonBase>
          </Box>
        );
      })}
      {(missing.length > 0 || !f.sla) && <Chip icon={<AddIcon />} label="Koşul ekle" variant="outlined" onClick={(e) => setMenu({ el: e.currentTarget, kind: "add" })} sx={{ height: 34 }} />}
      <Menu anchorEl={menu?.el} open={!!menu} onClose={() => setMenu(null)}>
        {menu?.kind === "add" ? [
          <ListSubheader key="b" role="presentation">Hangi koşul?</ListSubheader>,
          ...missing.map((k) => <MenuItem key={k} onClick={() => setMenu({ el: menu.el, kind: k })}>{NAMES[k]}</MenuItem>),
          !f.sla && <MenuItem key="sla" onClick={() => { setMenu(null); onChange({ ...f, sla: true }); }}>SLA'yı aşanlar</MenuItem>,
          support && !f.unassigned && !f.assignee && <MenuItem key="un" onClick={() => { setMenu(null); onChange({ ...f, unassigned: true }); }}>Atanmamış olanlar</MenuItem>,
        ] : list?.map((o) => <MenuItem key={o.value} selected={chips.some((c) => c.kind === menu!.kind && c.value === o.label)} onClick={() => pick(menu!.kind as ChipKind, o.value)}>{o.label}</MenuItem>)}
      </Menu>
    </Stack>
  );
}
