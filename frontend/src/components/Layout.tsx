import { Suspense, useEffect, useRef, useState, type ReactNode } from "react";
import { NavLink, Outlet, useLocation, useNavigate } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import {
  Badge, Box, Button, Divider, Drawer, IconButton, List, ListItem, ListItemButton, ListItemIcon, ListItemText, Paper, Stack, Tooltip, Typography,
  useMediaQuery, useTheme,
} from "@mui/material";
import HomeIcon from "@mui/icons-material/HomeOutlined";
import FolderIcon from "@mui/icons-material/FolderOutlined";
import SupportIcon from "@mui/icons-material/ConfirmationNumberOutlined";
import ApprovalIcon from "@mui/icons-material/FactCheckOutlined";
import BookIcon from "@mui/icons-material/MenuBookOutlined";
import ChatIcon from "@mui/icons-material/ForumOutlined";
import AddIcon from "@mui/icons-material/Add";
import DashboardIcon from "@mui/icons-material/DashboardOutlined";
import IncidentIcon from "@mui/icons-material/CampaignOutlined";
import RadarIcon from "@mui/icons-material/Radar";
import RepeatIcon from "@mui/icons-material/RepeatOutlined";
import AskIcon from "@mui/icons-material/ManageSearch";
import PeopleIcon from "@mui/icons-material/PeopleOutlined";
import SpeedIcon from "@mui/icons-material/SpeedOutlined";
import ReportIcon from "@mui/icons-material/AssessmentOutlined";
import TypesIcon from "@mui/icons-material/DynamicFormOutlined";
import SettingsIcon from "@mui/icons-material/SettingsOutlined";
import MonitorIcon from "@mui/icons-material/MonitorHeartOutlined";
import BoltIcon from "@mui/icons-material/BoltOutlined";
import QuickReplyIcon from "@mui/icons-material/QuickreplyOutlined";
import CollapseIcon from "@mui/icons-material/KeyboardDoubleArrowLeft";
import MenuIcon from "@mui/icons-material/Menu";
import TopBar from "./TopBar";
import CommandPalette from "./CommandPalette";
import WelcomeTour from "./WelcomeTour";
import ErrorBoundary from "./ErrorBoundary";
import { PageSkeleton } from "./ui";
import { Wings } from "./Trail";
import { useAuth } from "../auth";
import { api, isManagerRole, isSupportRole, type MyApproval } from "../api";
import { useLiveUpdates } from "../live";
import { useThemeMode } from "../theme";

const WIDE = 252, RAIL = 72;
const RAIL_KEY = "kdp_rail";
const readRail = () => { try { return localStorage.getItem(RAIL_KEY) === "1"; } catch { return false; } };
type NavItem = { to: string; label: string; icon: ReactNode; count?: number };
type NavGroup = { title?: string; items: NavItem[] };

const NAV_TEXT = "rgba(236,244,241,0.84)", NAV_MUTED = "rgba(236,244,241,0.66)";

function navGroups(role: string | undefined, approvals: number): NavGroup[] {
  const support = isSupportRole(role), manager = isManagerRole(role);
  return [
    { items: [
      { to: "/", label: "Ana sayfa", icon: <HomeIcon /> },
      { to: "/tickets", label: support ? "Talepler" : "Taleplerim", icon: <SupportIcon /> },
      ...(manager || approvals > 0 ? [{ to: "/approvals", label: "Onaylarım", icon: <ApprovalIcon />, count: approvals }] : []),
      { to: "/kb", label: "Bilgi bankası", icon: <BookIcon /> },
      { to: "/assistant", label: "Asistana sor", icon: <ChatIcon /> },
      { to: "/projects", label: "Projeler", icon: <FolderIcon /> },
    ] },
    ...(support ? [{ title: "Destek", items: [
      { to: "/problems", label: "Tekrarlayan sorunlar", icon: <RepeatIcon /> },
      { to: "/incidents", label: "Büyük olaylar", icon: <IncidentIcon /> },
      { to: "/insights/gaps", label: "Bilgi boşlukları", icon: <RadarIcon /> },
      { to: "/canned", label: "Hazır yanıtlar", icon: <QuickReplyIcon /> },
    ] }] : []),
    { title: support ? "Analiz" : undefined, items: [
      { to: "/ask-data", label: "Cümleyle arama", icon: <AskIcon /> },
      ...(manager ? [
        { to: "/dashboard", label: "Gösterge paneli", icon: <DashboardIcon /> },
        { to: "/reports", label: "Raporlar", icon: <ReportIcon /> },
        { to: "/performance", label: "Performans", icon: <SpeedIcon /> },
      ] : []),
    ] },
    ...(manager ? [{ title: "Yönetim", items: [
      { to: "/users", label: "Kullanıcılar", icon: <PeopleIcon /> },
      { to: "/request-types", label: "Talep türleri", icon: <TypesIcon /> },
      { to: "/automation", label: "Otomasyon", icon: <BoltIcon /> },
      { to: "/settings", label: "Ayarlar", icon: <SettingsIcon /> },
      { to: "/system", label: "Sistem ve denetim", icon: <MonitorIcon /> },
    ] }] : []),
  ];
}

// Bekleyen onay sayısı: yan menü rozeti ve ana sayfa aynı sorguyu paylaşır
export const usePendingApprovals = (enabled = true) => useQuery({
  queryKey: ["approvals", "pending"], enabled, refetchInterval: 60_000,
  queryFn: async () => (await api.get<MyApproval[]>("/api/approvals/mine", { params: { status: "pending" } })).data,
});

export default function Layout() {
  const { user } = useAuth();
  const nav = useNavigate();
  const loc = useLocation();
  const mobile = useMediaQuery(useTheme().breakpoints.down("md"), { noSsr: true });
  const [drawer, setDrawer] = useState(false);
  const [palette, setPalette] = useState<string | null>(null);   // null: kapalı, metin: açılış yazısı
  const [rail, setRail] = useState(readRail);
  const live = useLiveUpdates(user?.id);
  const { colors } = useThemeMode();
  const approvals = usePendingApprovals().data?.length ?? 0;
  const groups = navGroups(user?.role, approvals);

  // Sayfa değişince menü kapanır ve odak içeriğe geçer (ekran okuyucu yeni sayfayı duyurur)
  useEffect(() => { setDrawer(false); window.scrollTo(0, 0); }, [loc.pathname]);
  useEffect(() => {
    const all = groups.flatMap((g) => g.items);
    const hit = all.filter((n) => n.to !== "/" && loc.pathname.startsWith(n.to)).sort((a, b) => b.to.length - a.to.length)[0];
    const name = loc.pathname === "/tickets/new" ? "Yeni talep" : hit?.label ?? (loc.pathname === "/profile" ? "Profil" : "Ana sayfa");
    document.title = `${approvals ? `(${approvals}) ` : ""}${name} · ESENN`;
  }, [loc.pathname, approvals]);   // eslint-disable-line react-hooks/exhaustive-deps

  // Klavye kısayolları: Ctrl/⌘+K komut paleti, "c" yeni talep (yazı alanında değilken)
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const el = e.target as HTMLElement | null;
      const busy = /^(INPUT|TEXTAREA|SELECT)$/.test(el?.tagName ?? "") || el?.isContentEditable || !!el?.closest?.("[role=dialog],[role=combobox],[role=listbox],[role=menu]");
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") { e.preventDefault(); setPalette((p) => (p === null ? "" : null)); }
      else if (!busy && !e.ctrlKey && !e.metaKey && !e.altKey && e.key === "c") { e.preventDefault(); nav("/tickets/new"); }
      else if (!busy && e.key === "?") { e.preventDefault(); setPalette("?"); }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [nav]);

  // Uzun menüde açık sayfanın satırı görünür kalsın
  const navBox = useRef<HTMLDivElement>(null);
  useEffect(() => { navBox.current?.querySelector(".active")?.scrollIntoView({ block: "nearest" }); }, [loc.pathname, rail]);

  const toggleRail = () => setRail((r) => { try { localStorage.setItem(RAIL_KEY, r ? "0" : "1"); } catch { /* yok say */ } return !r; });
  const narrow = rail && !mobile;

  const item = (n: NavItem) => {
    const button = (
      <ListItemButton component={NavLink} to={n.to} end={n.to === "/"} aria-label={narrow ? n.label : undefined}
        sx={{
          borderRadius: 2, py: 0.8, px: narrow ? 0 : 1.25, justifyContent: narrow ? "center" : "flex-start", color: NAV_TEXT, minHeight: 38,
          "& .wing": { opacity: 0, transform: "scale(.4)", transition: "opacity .2s, transform .25s" },
          "&:hover": { bgcolor: "rgba(255,255,255,0.07)", color: "#fff" },
          "&.active": { bgcolor: "rgba(255,255,255,0.13)", color: "#fff", fontWeight: 700, "& .wing": { opacity: 1, transform: "none" } },
          "&:focus-visible": { outlineColor: "#fff", outlineOffset: -2 },
        }}>
        <ListItemIcon sx={{ minWidth: narrow ? 0 : 34, color: "inherit", "& svg": { fontSize: 20 } }}>
          <Badge variant="dot" color="secondary" invisible={!narrow || !n.count}>{n.icon}</Badge>
        </ListItemIcon>
        {!narrow && <>
          <ListItemText primary={n.label} slotProps={{ primary: { variant: "body2", noWrap: true, sx: { fontWeight: "inherit" } } }} />
          {n.count ? (
            <Box component="span" aria-label={`${n.count} bekleyen`} sx={{ minWidth: 20, px: 0.6, borderRadius: 10, bgcolor: "#fff", color: "#17201e", fontSize: 12, fontWeight: 700, textAlign: "center", lineHeight: "20px" }}>{n.count}</Box>
          ) : <Box className="wing" sx={{ display: "flex", color: colors.secondary }}><Wings size={15} /></Box>}
        </>}
      </ListItemButton>
    );
    return <ListItem key={n.to} disablePadding sx={{ mb: 0.25 }}>{narrow ? <Tooltip title={n.label} placement="right">{button}</Tooltip> : button}</ListItem>;
  };

  const sidebar = (
    <Box component="nav" aria-label="Ana menü" sx={{ width: narrow ? RAIL : WIDE, px: 1.5, pt: 2, pb: 1.5, display: "flex", flexDirection: "column", height: "100%",
      bgcolor: colors.sidebar, color: "#ecf4f1", transition: "width .2s, background-color .25s", overflow: "hidden" }}>
      <Stack direction="row" spacing={1.25} sx={{ alignItems: "center", px: narrow ? 0.25 : 0.5, mb: 2, minHeight: 44 }}>
        <Box component="img" src="/esenn-logo.svg" alt="" width={40} height={40} sx={{ width: 40, height: 40, flexShrink: 0 }} />
        {!narrow && (
          <Box sx={{ minWidth: 0 }}>
            <Typography component="div" sx={{ fontWeight: 800, fontSize: 19, lineHeight: 1.15, letterSpacing: 1.2 }}>ESENN</Typography>
            <Typography variant="caption" noWrap component="div" sx={{ color: NAV_MUTED }}>{user?.tenantName}</Typography>
          </Box>
        )}
      </Stack>
      <Box ref={navBox} sx={{ flex: 1, overflowY: "auto", mx: -0.5, px: 0.5, scrollbarWidth: "thin", scrollbarColor: "rgba(255,255,255,.2) transparent" }}>
        {groups.map((g, i) => (
          <Box key={g.title ?? i} sx={{ mt: i ? 1.75 : 0 }}>
            {g.title && !narrow && <Typography id={`nav-${i}`} component="h2" sx={{ fontSize: 12, fontWeight: 600, color: NAV_MUTED, px: 1.25, mb: 0.5 }}>{g.title}</Typography>}
            {g.title && narrow && <Divider sx={{ borderColor: "rgba(255,255,255,0.14)", mb: 1.25, mx: 1 }} />}
            <List dense disablePadding aria-labelledby={g.title && !narrow ? `nav-${i}` : undefined}>{g.items.map(item)}</List>
          </Box>
        ))}
      </Box>
      {!mobile && (
        <Tooltip title={narrow ? "Menüyü genişlet" : ""} placement="right">
          <Button onClick={toggleRail} aria-label={narrow ? "Menüyü genişlet" : "Menüyü daralt"} aria-expanded={!narrow} size="small"
            sx={{ color: NAV_MUTED, justifyContent: narrow ? "center" : "flex-start", minWidth: 0, mt: 1, px: 1.25, "&:hover": { color: "#fff", bgcolor: "rgba(255,255,255,0.07)" }, "&:focus-visible": { outlineColor: "#fff" } }}>
            <CollapseIcon sx={{ fontSize: 18, transform: narrow ? "rotate(180deg)" : "none", mr: narrow ? 0 : 1 }} />{!narrow && "Menüyü daralt"}
          </Button>
        </Tooltip>
      )}
    </Box>
  );

  return (
    <Box sx={{ display: "flex", minHeight: "100vh" }}>
      <Box component="a" href="#icerik" sx={{ position: "fixed", left: 12, top: -60, zIndex: 2000, bgcolor: "background.paper", color: "primary.main", px: 2, py: 1, borderRadius: 2, fontWeight: 700, "&:focus": { top: 12 } }}>
        İçeriğe geç
      </Box>
      {mobile
        ? <Drawer open={drawer} onClose={() => setDrawer(false)} slotProps={{ paper: { sx: { border: 0 } } }}>{sidebar}</Drawer>
        : <Box sx={{ flexShrink: 0, position: "sticky", top: 0, height: "100vh" }}>{sidebar}</Box>}
      <Box sx={{ flex: 1, minWidth: 0, display: "flex", flexDirection: "column" }}>
        <TopBar mobile={mobile} onPalette={() => setPalette("")} live={live} />
        <Box component="main" id="icerik" tabIndex={-1}
          sx={{ flex: 1, outline: "none !important", width: "100%", maxWidth: 1440, mx: "auto", px: { xs: 2, sm: 3, lg: 4 }, pt: { xs: 2, md: 3 }, pb: { xs: 12, md: 5 } }}>
          <ErrorBoundary resetKey={loc.pathname}><Suspense fallback={<PageSkeleton />}><Outlet /></Suspense></ErrorBoundary>
        </Box>
      </Box>
      {mobile && <BottomNav approvals={approvals} showApprovals={isManagerRole(user?.role) || approvals > 0} onMenu={() => setDrawer(true)} />}
      {palette !== null && <CommandPalette initial={palette} onClose={() => setPalette(null)} />}
      <WelcomeTour />
    </Box>
  );
}

// Telefonda en sık kullanılan beş yer başparmağın altında
function BottomNav({ approvals, showApprovals, onMenu }: { approvals: number; showApprovals: boolean; onMenu: () => void }) {
  const nav = useNavigate();
  const { pathname } = useLocation();
  const tab = (to: string, label: string, icon: ReactNode) => {
    const on = to === "/" ? pathname === "/" : pathname.startsWith(to) && pathname !== "/tickets/new";
    return (
      <Box component={NavLink} to={to} aria-current={on ? "page" : undefined}
        sx={{ flex: 1, minWidth: 0, display: "flex", flexDirection: "column", alignItems: "center", gap: 0.25, py: 1, textDecoration: "none", fontSize: 11.5, fontWeight: on ? 700 : 500, color: on ? "primary.main" : "text.secondary", "& svg": { fontSize: 22 } }}>
        {icon}{label}
      </Box>
    );
  };
  return (
    <Paper component="nav" aria-label="Alt menü" square elevation={0}
      sx={{ position: "fixed", bottom: 0, left: 0, right: 0, zIndex: 1100, borderTop: 1, borderColor: "divider", display: "flex", alignItems: "center", pb: "env(safe-area-inset-bottom)" }}>
      {tab("/", "Ana sayfa", <HomeIcon />)}
      {tab("/tickets", "Talepler", <SupportIcon />)}
      <Box sx={{ px: 0.5 }}>
        <IconButton aria-label="Yeni talep oluştur" onClick={() => nav("/tickets/new")}
          sx={{ bgcolor: "secondary.main", color: "secondary.contrastText", width: 48, height: 48, "&:hover": { bgcolor: "secondary.dark" } }}><AddIcon /></IconButton>
      </Box>
      {showApprovals ? tab("/approvals", "Onaylar", <Badge badgeContent={approvals} color="error"><ApprovalIcon /></Badge>) : tab("/assistant", "Asistan", <ChatIcon />)}
      <Box component="button" type="button" onClick={onMenu}
        sx={{ flex: 1, border: 0, bgcolor: "transparent", font: "inherit", fontSize: 11.5, fontWeight: 500, color: "text.secondary", display: "flex", flexDirection: "column", alignItems: "center", gap: 0.25, py: 1, cursor: "pointer", "& svg": { fontSize: 22 } }}>
        <MenuIcon />Menü
      </Box>
    </Paper>
  );
}
