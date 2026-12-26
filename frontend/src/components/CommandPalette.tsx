import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Box, Chip, Dialog, InputBase, List, ListItemButton, Stack, Typography } from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import AddIcon from "@mui/icons-material/AddCircleOutlined";
import GoIcon from "@mui/icons-material/SubdirectoryArrowRight";
import TicketIcon from "@mui/icons-material/ConfirmationNumberOutlined";
import ArticleIcon from "@mui/icons-material/ArticleOutlined";
import ThemeIcon from "@mui/icons-material/DarkModeOutlined";
import AiIcon from "@mui/icons-material/AutoAwesomeOutlined";
import AskIcon from "@mui/icons-material/ManageSearch";
import { api, statusLabel, TICKET_STATUSES, type SearchResult } from "../api";
import { useAuth } from "../auth";
import { shortcutLabel } from "../platform";
import { ticketLink } from "../tickets";
import { parseAsk } from "../askdata";
import { useThemeMode } from "../theme";
import { TypeIcon } from "./common";

interface Cmd { id: string; group: string; label: string; hint?: string; icon: ReactNode; run: () => void; keywords?: string }

// Ctrl/⌘+K: her şeye klavyeden ulaşın. Sayfalar, işlemler ve canlı arama sonuçları tek listede.
export default function CommandPalette({ initial, onClose }: { initial: string; onClose: () => void }) {
  const nav = useNavigate();
  const { user, logout } = useAuth();
  const { toggle } = useThemeMode();
  const isManager = user?.role === "Manager" || user?.role === "Admin";
  const isSupport = isManager || user?.role === "Agent";
  const [text, setText] = useState(initial);
  const [q, setQ] = useState("");
  const [sel, setSel] = useState(0);
  const listRef = useRef<HTMLUListElement>(null);

  useEffect(() => { const t = setTimeout(() => setQ(text.trim()), 200); return () => clearTimeout(t); }, [text]);

  // "?" ile başlayan ya da soru cümlesi gibi duran yazı "cümleyle arama"ya gider
  const ask = parseAsk(text);

  const res = useQuery({
    queryKey: ["search", q],
    queryFn: async () => (await api.get<SearchResult>("/api/search", { params: { q } })).data,
    enabled: q.length >= 2 && !text.startsWith("?"),
  });

  const go = (to: string) => () => { onClose(); nav(to); };
  const base: Cmd[] = useMemo(() => {
    const pages: [string, string, string?][] = [
      ["/", "Ana sayfa", "sizin için"], ["/projects", "Projeler"], ["/tickets", isSupport ? "Talepler" : "Taleplerim", "ticket"], ["/approvals", "Onaylarım", "onay bekleyen"], ["/kb", "Bilgi bankası", "makale"],
      ["/assistant", "Asistan", "yapay zeka soru"], ["/ask-data", "Cümleyle arama", "rapor sorgu filtre"], ["/profile", "Profil", "tema görünüm"], ["/profile?tab=guvenlik", "Güvenlik ve oturumlar", "şifre mfa iki adımlı"],
      ...(isSupport ? [
        ["/tickets?tab=all", "Tüm talepler", "kuyruk destek"], ["/incidents", "Büyük olaylar", "incident"], ["/insights/gaps", "Bilgi boşlukları", "radar"], ["/problems", "Tekrarlayan sorunlar", "problem kök neden"],
        ["/tickets?sla=breached", "SLA süresi aşılan talepler"],
      ] as [string, string, string?][] : []),
      ...(isManager ? [
        ["/dashboard", "Gösterge paneli"], ["/performance", "Performans", "sla memnuniyet csat"], ["/performance?tab=savings", "Tasarruf paneli", "roi tl saat"],
        ["/users", "Kullanıcılar", "davet"], ["/reports", "Raporlar", "excel indir"], ["/request-types", "Talep türleri", "form onay adımı"], ["/automation", "Otomasyon", "kural"],
        ["/settings", "Ayarlar", "sla mesai hedef"], ["/settings?tab=kimlik", "Kimlik ve güvenlik ayarları", "sso microsoft entra mfa"], ["/system", "Sistem durumu", "sağlık health"], ["/system?tab=audit", "Denetim kaydı", "audit log kvkk"]
      ] as [string, string, string?][] : []),
    ];
    return [
      { id: "new-ticket", group: "İşlemler", label: "Yeni talep oluştur", hint: "sorun bildir", icon: <AddIcon fontSize="small" />, run: go("/tickets/new"), keywords: "yeni talep" },
      { id: "ask", group: "İşlemler", label: "Asistana sor", icon: <AiIcon fontSize="small" />, run: go("/assistant") },
      { id: "theme", group: "İşlemler", label: "Temayı değiştir", hint: "aydınlık / karanlık", icon: <ThemeIcon fontSize="small" />, run: () => { toggle(); onClose(); }, keywords: "dark light" },
      { id: "logout", group: "İşlemler", label: "Çıkış yap", icon: <GoIcon fontSize="small" />, run: async () => { onClose(); await logout(); nav("/login"); } },
      ...pages.map(([to, label, kw]) => ({ id: to, group: "Git", label, icon: <GoIcon fontSize="small" />, run: go(to), keywords: kw })),
    ];
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [isManager, isSupport]);

  const items: Cmd[] = useMemo(() => {
    const t = text.toLocaleLowerCase("tr");
    const local = base.filter((c) => !t || `${c.label} ${c.keywords ?? ""} ${c.hint ?? ""}`.toLocaleLowerCase("tr").includes(t));
    const r = res.data;
    const found: Cmd[] = q.length >= 2 && r ? [
      ...r.items.map((i) => ({ id: `i-${i.key}`, group: "İş öğeleri", label: `${i.key} ${i.title}`, hint: statusLabel(i.status), icon: <TypeIcon type={i.type} />, run: go(`/projects/${i.projectKey}?item=${i.key}`) })),
      ...r.tickets.map((x) => ({ id: `t-${x.id}`, group: "Talepler", label: x.title, hint: TICKET_STATUSES[x.status] ?? x.status, icon: <TicketIcon fontSize="small" />, run: go(ticketLink(x.id, isSupport)) })),
      ...r.articles.map((a) => ({ id: `a-${a.id}`, group: "Makaleler", label: a.title, hint: a.category, icon: <ArticleIcon fontSize="small" />, run: go(`/kb?article=${a.id}`) })),
    ] : [];
    const asking: Cmd[] = ask.question.length >= 3 ? [{ id: "ask-data", group: "Cümleyle arama", label: `“${ask.question}”`, hint: "taleplerde ara", icon: <AskIcon fontSize="small" />,
      run: go(`/ask-data?q=${encodeURIComponent(ask.question)}`) }] : [];
    if (ask.explicit) return asking;
    return ask.likely ? [...asking, ...found, ...local.slice(0, 5)] : [...local.slice(0, t ? 8 : 12), ...found, ...asking];
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [text, q, res.data, base]);

  useEffect(() => { setSel(0); }, [text]);
  useEffect(() => {
    listRef.current?.querySelector<HTMLElement>(`[data-idx="${sel}"]`)?.scrollIntoView({ block: "nearest" });
  }, [sel]);

  const onKey = (e: React.KeyboardEvent) => {
    if (e.key === "ArrowDown") { e.preventDefault(); setSel((s) => Math.min(items.length - 1, s + 1)); }
    else if (e.key === "ArrowUp") { e.preventDefault(); setSel((s) => Math.max(0, s - 1)); }
    else if (e.key === "Enter") { e.preventDefault(); items[sel]?.run(); }
  };

  let lastGroup = "";
  return (
    <Dialog open aria-label="Ara ve git" onClose={onClose} fullWidth maxWidth="sm" slotProps={{ paper: { sx: { position: "absolute", top: { xs: 8, sm: "12vh" }, m: { xs: 1, sm: 2 }, width: { xs: "calc(100% - 16px)" } } } }}>
      <Stack direction="row" spacing={1.5} sx={{ alignItems: "center", px: 2, py: 1.5, borderBottom: 1, borderColor: "divider" }}>
        <SearchIcon color="action" />
        <InputBase autoFocus fullWidth placeholder="Sayfa, talep, makale ara ya da ? ile soru sor"
          value={text} onChange={(e) => setText(e.target.value)} onKeyDown={onKey} sx={{ fontSize: 16 }}
          inputProps={{ "aria-label": "Ara ya da soru sor", role: "combobox", "aria-expanded": true, "aria-controls": "palet-liste", "aria-activedescendant": items[sel] ? `palet-${sel}` : undefined }} />
        <Chip size="small" label="Esc" variant="outlined" />
      </Stack>
      <List ref={listRef} id="palet-liste" role="listbox" aria-label="Sonuçlar" dense sx={{ maxHeight: 420, overflowY: "auto", py: 1 }}>
        {items.length === 0 && (
          <Typography component="li" variant="body2" sx={{ p: 2 }} color="text.secondary">
            {ask.explicit ? "Sorunuzu normal bir cümleyle yazın. Örnek: geçen ay muhasebede SLA'yı aşan talepler" : res.isFetching ? "Aranıyor…" : "Sonuç yok. Başka bir kelime deneyin."}
          </Typography>
        )}
        {items.map((c, i) => {
          const header = c.group !== lastGroup ? (lastGroup = c.group) : null;
          return (
            <Box key={c.id} role="presentation" component="li" sx={{ listStyle: "none" }}>
              {header && <Typography variant="caption" color="text.secondary" sx={{ px: 2, display: "block", lineHeight: 2.2, fontWeight: 600 }}>{header}</Typography>}
              <ListItemButton component="div" role="option" id={`palet-${i}`} aria-selected={i === sel} tabIndex={-1} data-idx={i} selected={i === sel} onMouseEnter={() => setSel(i)} onClick={c.run} sx={{ mx: 1, borderRadius: 1 }}>
                <Stack direction="row" spacing={1.5} sx={{ alignItems: "center", width: "100%" }}>
                  <Box sx={{ display: "flex", color: "text.secondary" }}>{c.icon}</Box>
                  <Typography variant="body2" noWrap sx={{ flex: 1 }}>{c.label}</Typography>
                  {c.hint && <Typography variant="caption" color="text.secondary" noWrap>{c.hint}</Typography>}
                </Stack>
              </ListItemButton>
            </Box>
          );
        })}
      </List>
      <Stack direction="row" spacing={2} sx={{ px: 2, py: 1, borderTop: 1, borderColor: "divider", color: "text.secondary" }}>
        <Typography variant="caption">↑↓ seç</Typography>
        <Typography variant="caption">↵ aç</Typography>
        <Typography variant="caption">? soru sor</Typography>
        <Typography variant="caption" sx={{ display: { xs: "none", sm: "block" } }}>{shortcutLabel} her yerden aç</Typography>
      </Stack>
    </Dialog>
  );
}
