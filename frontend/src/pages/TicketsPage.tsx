import { useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Box, Button, ButtonBase, Card, Chip, InputAdornment, LinearProgress, MenuItem, Pagination, Stack, Tab, Table, TableBody, TableCell,
  TableHead, TableRow, Tabs, TextField, ToggleButton, ToggleButtonGroup, Typography, useMediaQuery, useTheme,
} from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import StarIcon from "@mui/icons-material/StarRounded";
import {
  api, errorMessage, isSupportRole, MANUAL_STATUSES, PRIORITIES, TICKET_STATUSES, timeAgo, type Ticket, type TicketPage, type UserLite,
} from "../api";
import { useAuth } from "../auth";
import { readTicketFilters, writeTicketFilters, type TicketFilters } from "../helpers";
import { currentStage, isTicketOpen } from "../tickets";
import { Person, PriorityText } from "../components/common";
import { TicketTrail } from "../components/Trail";
import { EmptyState, ErrorState, ListSkeleton, PageHeader } from "../components/ui";
import TicketDialog from "../components/TicketDialog";
import { CsatDialog, CsatStars, SlaChip } from "../components/SlaCsat";

const PAGE_SIZE = 25;
const isOpen = (t: Ticket) => isTicketOpen(t.status) || t.status === "pending_approval";
const slaOf = (t: Ticket) => (t.sla?.response === "breached" || t.sla?.resolution === "breached") ? "breached"
  : (t.sla?.response === "at_risk" || t.sla?.resolution === "at_risk") ? "at_risk" : "ok";
const matches = (t: Ticket, q: string) => {
  if (!q) return true;
  const s = q.toLocaleLowerCase("tr-TR");
  return t.title.toLocaleLowerCase("tr-TR").includes(s) || t.description.toLocaleLowerCase("tr-TR").includes(s);
};

function useDebounce<T>(value: T, ms: number) {
  const [v, setV] = useState(value);
  useEffect(() => { const t = setTimeout(() => setV(value), ms); return () => clearTimeout(t); }, [value, ms]);
  return v;
}

export default function TicketsPage() {
  const { user } = useAuth();
  const nav = useNavigate();
  const qc = useQueryClient();
  const theme = useTheme();
  const phone = useMediaQuery(theme.breakpoints.down("sm"));
  const narrow = useMediaQuery(theme.breakpoints.down("lg"));
  const [params, setParams] = useSearchParams();
  const isManager = isSupportRole(user?.role);   // destek ekibi: tüm kuyruk, atama, durum

  // Filtreler adres çubuğunda: yenileyince kaybolmaz, bağlantı paylaşılabilir
  const f = readTicketFilters(params, isManager);
  const setF = (patch: Partial<TicketFilters>) => {
    const next = { ...f, ...patch };
    if (!("page" in patch)) next.page = 1;          // filtre değişince ilk sayfaya dön
    setParams(writeTicketFilters(next, params), { replace: true });
  };
  const [search, setSearch] = useState(f.q);
  const q = useDebounce(search.trim(), 350);
  useEffect(() => { if (q !== f.q) setF({ q }); /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [q]);
  const searchRef = useRef<HTMLInputElement>(null);
  useEffect(() => {
    // "/" tuşu arama kutusuna odaklar (yazı alanındayken değil)
    const onKey = (e: KeyboardEvent) => {
      const tag = (e.target as HTMLElement)?.tagName;
      if (e.key === "/" && tag !== "INPUT" && tag !== "TEXTAREA") { e.preventDefault(); searchRef.current?.focus(); }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  const [error, setError] = useState("");
  const openId = params.get("open");
  const rateId = params.get("rate");
  const dropParam = (k: string) => { params.delete(k); params.delete("created"); setParams(params, { replace: true }); };

  const mine = useQuery({ queryKey: ["myTickets"], queryFn: async () => (await api.get<Ticket[]>("/api/tickets/mine")).data });
  const all = useQuery({
    queryKey: ["allTickets", f.q, f.sla, f.open, f.page], enabled: isManager && f.tab === "all",
    placeholderData: keepPreviousData,
    queryFn: async () => (await api.get<TicketPage>("/api/tickets", {
      params: { page: f.page, pageSize: PAGE_SIZE, search: f.q || undefined, open: f.open || undefined, sla: f.sla === "all" ? undefined : f.sla },
    })).data,
  });
  const users = useQuery({ queryKey: ["users"], enabled: isManager, queryFn: async () => (await api.get<UserLite[]>("/api/users")).data });

  const refresh = () => { qc.invalidateQueries({ queryKey: ["myTickets"] }); qc.invalidateQueries({ queryKey: ["allTickets"] }); };
  const assign = useMutation({
    mutationFn: ({ id, uid }: { id: string; uid: string }) => api.put(`/api/tickets/${id}/assignee`, { assigneeId: uid || null }),
    onSuccess: refresh, onError: (e) => setError(errorMessage(e)),
  });
  const status = useMutation({
    mutationFn: ({ id, s }: { id: string; s: string }) => api.patch(`/api/tickets/${id}/status`, { status: s }),
    onSuccess: refresh, onError: (e) => setError(errorMessage(e)),
  });

  // "Benim taleplerim" küçük bir liste: tarayıcıda süzülür. "Tüm talepler" sunucuda sayfalanır.
  const mineRows = useMemo(() => (mine.data ?? []).filter((t) =>
    matches(t, f.q) && (!f.open || isOpen(t)) && (f.sla === "all" || (isOpen(t) && slaOf(t) === f.sla))), [mine.data, f.q, f.open, f.sla]);
  const mineCounts = useMemo(() => {
    const open = (mine.data ?? []).filter((t) => isOpen(t) && matches(t, f.q));
    return { breached: open.filter((t) => slaOf(t) === "breached").length, atRisk: open.filter((t) => slaOf(t) === "at_risk").length };
  }, [mine.data, f.q]);

  const showAll = f.tab === "all" && isManager;
  const minePages = Math.max(1, Math.ceil(mineRows.length / PAGE_SIZE));
  const total = showAll ? all.data?.total ?? 0 : mineRows.length, pages = showAll ? all.data?.pages ?? 1 : minePages, page = Math.min(f.page, pages);
  const rows = showAll ? all.data?.items ?? [] : mineRows.slice((page - 1) * PAGE_SIZE, page * PAGE_SIZE);
  const counts = showAll ? all.data?.counts ?? { breached: 0, atRisk: 0 } : mineCounts;
  const loading = showAll ? all.isLoading : mine.isLoading;
  const toRate = (mine.data ?? []).filter((t) => t.reporterId === user?.id && !isOpen(t) && !t.csat);

  // Diyalogda açılacak talep bu sayfada yoksa (bildirimden gelinmişse) tek başına getir
  const known = [...(all.data?.items ?? []), ...(mine.data ?? [])];
  const single = useQuery({
    queryKey: ["ticket", openId ?? rateId], enabled: !!(openId ?? rateId) && !known.some((t) => t.id === (openId ?? rateId)),
    queryFn: async () => (await api.get<Ticket>(`/api/tickets/${openId ?? rateId}`)).data, retry: false,
  });
  const find = (id: string | null) => (id ? known.find((t) => t.id === id) ?? (single.data?.id === id ? single.data : null) : null);

  const statusCell = (t: Ticket) => {
    const canStatus = (t.assigneeId === user?.id || isManager) && t.status !== "pending_approval";
    return canStatus ? (
      <TextField select size="small" value={t.status} sx={{ minWidth: 104 }} onClick={(e) => e.stopPropagation()}
        onChange={(e) => status.mutate({ id: t.id, s: e.target.value })} slotProps={{ htmlInput: { "aria-label": "Durum" } }}>
        {MANUAL_STATUSES.map((k) => <MenuItem key={k} value={k}>{TICKET_STATUSES[k]}</MenuItem>)}
      </TextField>
    ) : <Chip size="small" variant="outlined" label={TICKET_STATUSES[t.status] ?? t.status} />;
  };
  const badges = (t: Ticket) => (
    <Stack direction="row" spacing={0.5} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
      <Typography variant="caption" color="text.secondary">{[t.category, showAll && t.reporterName].filter(Boolean).join(" · ")} · {timeAgo(t.createdAt)}</Typography>
      {t.workItemKey && <Chip size="small" color="primary" variant="outlined" label={`→ ${t.workItemKey}`} sx={{ height: 20, fontSize: 12 }} />}
      {t.incidentId && <Chip size="small" color="error" variant="outlined" label="Büyük olay" sx={{ height: 20, fontSize: 12 }} />}
      {t.csat && <CsatStars value={t.csat.rating} />}
      {!t.csat && t.reporterId === user?.id && !isOpen(t) && (
        <Chip size="small" icon={<StarIcon />} label="Değerlendir"
          onClick={(e) => { e.stopPropagation(); setParams((p) => { p.set("rate", t.id); return p; }, { replace: true }); }} sx={{ height: 24, position: "relative", zIndex: 1 }} />
      )}
    </Stack>
  );
  const openTicket = (id: string) => setParams((p) => { p.set("open", id); return p; }, { replace: true });

  const empty = f.q ? <EmptyState title={`“${f.q}” için sonuç yok`} body="Daha kısa ya da farklı bir kelime deneyin." action={<Button onClick={() => { setSearch(""); setF({ q: "" }); }}>Aramayı temizle</Button>} />
    : f.sla !== "all" ? <EmptyState title={f.sla === "breached" ? "Süresi aşılan talep yok" : "Süresi dolmak üzere olan talep yok"} body="Bütün açık talepler hedefinde ilerliyor." />
      : showAll ? <EmptyState title="Henüz talep yok" body="Çalışanlar portaldan, asistandan ya da e-postayla talep açtığında burada görünür." />
        : <EmptyState title={f.open ? "Açık talebiniz yok" : "Henüz talep açmadınız"} body="Bir sorununuz ya da isteğiniz olduğunda türünü seçip birkaç bilgiyi doldurmanız yeterli." action={<Button variant="contained" onClick={() => nav("/tickets/new")}>Yeni talep</Button>} />;

  return (
    <>
      <PageHeader title={isManager ? "Talepler" : "Taleplerim"} />

      {toRate.length > 0 && f.tab === "mine" && (
        <Alert severity="info" icon={<StarIcon />} sx={{ mb: 2 }}
          action={<Button color="inherit" size="small" onClick={() => setParams((p) => { p.set("rate", toRate[0].id); return p; })}>Değerlendir</Button>}>
          {toRate.length === 1 ? `"${toRate[0].title}" çözüldü. Destek nasıldı?` : `${toRate.length} çözülmüş talebiniz değerlendirme bekliyor.`}
        </Alert>
      )}

      <Tabs value={f.tab} onChange={(_, v) => setF({ tab: v })} sx={{ mb: 2, borderBottom: 1, borderColor: "divider" }}>
        <Tab value="mine" label="Açtıklarım" />
        {isManager && <Tab value="all" label={all.data && f.tab === "all" ? `Tüm talepler (${all.data.total})` : "Tüm talepler"} />}
      </Tabs>

      <Stack direction={{ xs: "column", md: "row" }} spacing={1} sx={{ mb: 2, alignItems: { md: "center" } }}>
        <TextField size="small" placeholder="Başlık ya da açıklamada ara" value={search} inputRef={searchRef}
          onChange={(e) => setSearch(e.target.value)} sx={{ minWidth: { md: 300 } }}
          slotProps={{ input: { startAdornment: <InputAdornment position="start"><SearchIcon fontSize="small" /></InputAdornment> },
            htmlInput: { "aria-label": "Talep ara" } }} />
        <ToggleButtonGroup size="small" exclusive value={f.sla} onChange={(_, v) => v && setF({ sla: v })} sx={{ flexWrap: "wrap" }}>
          <ToggleButton value="all">Tümü</ToggleButton>
          <ToggleButton value="at_risk">Süresi dolmak üzere ({counts.atRisk})</ToggleButton>
          <ToggleButton value="breached">Süresi aşıldı ({counts.breached})</ToggleButton>
        </ToggleButtonGroup>
        <Chip label="Sadece açıklar" color={f.open ? "primary" : "default"} variant={f.open ? "filled" : "outlined"}
          disabled={f.sla !== "all"} onClick={() => setF({ open: !f.open })} sx={{ alignSelf: { xs: "flex-start", md: "center" } }} />
      </Stack>

      {error && <Alert severity="error" onClose={() => setError("")} sx={{ mb: 2 }}>{error}</Alert>}
      <ErrorState error={showAll ? all.error : mine.error} onRetry={() => (showAll ? all : mine).refetch()} sx={{ mb: 2 }} />
      <Box sx={{ height: 4, mb: 0.5 }}>{showAll && all.isFetching && !loading && <LinearProgress aria-label="Yenileniyor" />}</Box>

      {loading ? <ListSkeleton rows={7} height={phone ? 104 : 60} /> : rows.length === 0 ? <Card>{empty}</Card> : narrow ? (
        // Dar ekranda tablo yerine kart listesi
        <Stack component="ul" spacing={1.25} sx={{ m: 0, p: 0, listStyle: "none" }}>
          {rows.map((t) => (
            <Card key={t.id} component="li" sx={{ position: "relative", p: 1.75 }}>
              <ButtonBase onClick={() => openTicket(t.id)} sx={{ textAlign: "left", display: "block", width: "100%", "&::after": { content: '""', position: "absolute", inset: 0 } }}>
                <Typography component="span" sx={{ fontWeight: 700, overflowWrap: "anywhere" }}>{t.title}</Typography>
              </ButtonBase>
              {badges(t)}
              <Stack direction="row" spacing={1.5} sx={{ mt: 1.25, alignItems: "center" }}>
                <Box sx={{ width: 130, flexShrink: 0 }}><TicketTrail ticket={t} compact /></Box>
                <Typography variant="body2" sx={{ fontWeight: 600 }}>{currentStage(t).label}</Typography>
              </Stack>
              <Stack direction="row" spacing={1} sx={{ mt: 1.25, alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
                {t.sla && t.sla.resolution !== "none" && <SlaChip sla={t.sla} compact={!isOpen(t)} />}
                <Typography variant="body2" color="text.secondary">{PRIORITIES[t.priority] ?? t.priority} · {t.assigneeName ?? "Atanmadı"}</Typography>
              </Stack>
            </Card>
          ))}
        </Stack>
      ) : (
        <Card role="region" aria-label="Talep tablosu" tabIndex={0} sx={{ position: "relative", overflowX: "auto" }}>
          <Table sx={{ minWidth: 860, "& td": { py: 1.1 }, "& th, & td": { px: 1 }, "& .MuiSelect-select": { fontSize: 14, py: 0.9, pl: 1.25 } }} aria-label="Talepler">
            <TableHead>
              <TableRow>
                <TableCell sx={{ width: "30%", minWidth: 220 }}>Talep</TableCell><TableCell sx={{ width: 128 }}>Aşama</TableCell><TableCell>SLA</TableCell><TableCell>Öncelik</TableCell>
                <TableCell>Atanan</TableCell>{isManager && <TableCell>Durum</TableCell>}
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((t) => (
                <TableRow key={t.id} hover selected={t.id === openId}>
                  <TableCell sx={{ maxWidth: 360 }}>
                    <ButtonBase onClick={() => openTicket(t.id)} sx={{ textAlign: "left", display: "block", width: "100%", borderRadius: 1 }}>
                      <Typography variant="body2" component="span" sx={{ fontWeight: 700, "&:hover": { textDecoration: "underline" } }}>{t.title}</Typography>
                    </ButtonBase>
                    {badges(t)}
                  </TableCell>
                  <TableCell><TicketTrail ticket={t} compact /><Typography variant="caption" color="text.secondary">{currentStage(t).label}</Typography></TableCell>
                  <TableCell>{isOpen(t) ? <SlaChip sla={t.sla} /> : <SlaChip sla={t.sla} compact />}</TableCell>
                  <TableCell><PriorityText p={t.priority} /></TableCell>
                  <TableCell>
                    {isManager ? (
                      <TextField select size="small" value={t.assigneeId ?? ""} sx={{ minWidth: 112 }}
                        onChange={(e) => assign.mutate({ id: t.id, uid: e.target.value })} slotProps={{ htmlInput: { "aria-label": `${t.title}: atanan` }, select: { displayEmpty: true } }}>
                        <MenuItem value="">Atanmadı</MenuItem>
                        {(users.data ?? (t.assigneeId ? [{ id: t.assigneeId, fullName: t.assigneeName ?? "" }] : [])).map((u) => <MenuItem key={u.id} value={u.id}>{u.fullName}</MenuItem>)}
                      </TextField>
                    ) : <Person name={t.assigneeName} />}
                  </TableCell>
                  {isManager && <TableCell>{statusCell(t)}</TableCell>}
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Card>
      )}

      {pages > 1 && (
        <Stack direction="row" sx={{ mt: 2, alignItems: "center", justifyContent: "space-between", flexWrap: "wrap", gap: 1 }}>
          <Typography variant="caption" color="text.secondary">
            {(page - 1) * PAGE_SIZE + 1}–{Math.min(page * PAGE_SIZE, total)} / {total} talep
          </Typography>
          <Pagination count={pages} page={page} size={phone ? "small" : "medium"}
            onChange={(_, p) => { setF({ page: p }); window.scrollTo({ top: 0, behavior: "smooth" }); }} />
        </Stack>
      )}

      {openId && single.error && <Alert severity="warning" sx={{ mt: 2 }} onClose={() => dropParam("open")}>Bu talep bulunamadı ya da görme yetkiniz yok.</Alert>}
      <TicketDialog created={params.has("created")} ticket={find(openId)} onClose={() => dropParam("open")} />
      <CsatDialog ticket={find(rateId)} onClose={() => { dropParam("rate"); refresh(); }} />
    </>
  );
}
