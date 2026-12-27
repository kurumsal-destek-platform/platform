import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Avatar, Badge, Box, Button, ButtonBase, Divider, IconButton, List, ListItemButton, ListItemIcon, ListItemText, Menu, MenuItem, Popover, Stack, Tooltip, Typography,
} from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import AddIcon from "@mui/icons-material/Add";
import BellIcon from "@mui/icons-material/NotificationsNoneOutlined";
import DarkIcon from "@mui/icons-material/DarkModeOutlined";
import LightIcon from "@mui/icons-material/LightModeOutlined";
import PersonIcon from "@mui/icons-material/PersonOutlined";
import ShieldIcon from "@mui/icons-material/SecurityOutlined";
import LogoutIcon from "@mui/icons-material/Logout";
import { avatarColor, useThemeMode } from "../theme";
import { shortcutLabel } from "../platform";
import type { LiveState } from "../live";
import { api, roleLine, timeAgo, type NotificationT } from "../api";
import { useAuth } from "../auth";
import { initials } from "../people";
import { EmptyState, Kbd } from "./ui";

export default function TopBar({ mobile, onPalette, live }: { mobile: boolean; onPalette: () => void; live: LiveState }) {
  const nav = useNavigate();
  const { resolved, toggle } = useThemeMode();
  return (
    <Box component="header" sx={{ position: "sticky", top: 0, zIndex: 1050, bgcolor: "background.default", borderBottom: 1, borderColor: "divider" }}>
      <Stack direction="row" spacing={{ xs: 0.5, md: 1 }} sx={{ alignItems: "center", height: { xs: 56, md: 62 }, px: { xs: 1.5, sm: 3, lg: 4 }, maxWidth: 1440, mx: "auto" }}>
        {mobile && <Box component="img" src="/esenn-logo.svg" alt="ESENN" width={34} height={34} sx={{ mr: 0.5 }} />}
        {/* Tek arama yeri: sayfa, talep, makale, iş ve cümleyle soru hepsi komut paletinde */}
        <ButtonBase onClick={onPalette} aria-keyshortcuts="Control+K"
          sx={{ flex: 1, maxWidth: 480, height: 40, px: 1.5, borderRadius: 2.5, border: 1, borderColor: "divider", bgcolor: "background.paper", color: "text.secondary", justifyContent: "flex-start", gap: 1, "&:hover": { borderColor: "text.secondary" } }}>
          <SearchIcon fontSize="small" />
          <Typography variant="body2" noWrap sx={{ flex: 1, textAlign: "left" }}>{mobile ? "Ara ya da sor" : "Talep, makale, iş ara ya da ? ile soru sor"}</Typography>
          {!mobile && <Box aria-hidden sx={{ display: "flex" }}><Kbd>{shortcutLabel}</Kbd></Box>}
        </ButtonBase>
        <Box sx={{ flex: { xs: 0, md: 1 } }} />
        {!mobile && <LiveDot live={live} />}
        {!mobile && (
          <Tooltip title={<>Yeni talep <b>C</b></>}>
            <Button variant="contained" color="secondary" startIcon={<AddIcon />} onClick={() => nav("/tickets/new")}>Yeni talep</Button>
          </Tooltip>
        )}
        {!mobile && (
          <Tooltip title={resolved === "dark" ? "Aydınlık görünüm" : "Koyu görünüm"}>
            <IconButton onClick={toggle} aria-label={resolved === "dark" ? "Aydınlık görünüme geç" : "Koyu görünüme geç"}>{resolved === "dark" ? <LightIcon /> : <DarkIcon />}</IconButton>
          </Tooltip>
        )}
        <NotificationBell />
        <AccountMenu mobile={mobile} />
      </Stack>
    </Box>
  );
}

function LiveDot({ live }: { live: LiveState }) {
  const text = live === "live" ? "Canlı: değişiklikler anında görünür" : live === "connecting" ? "Canlı bağlantı kuruluyor" : "Canlı bağlantı yok; yeniden deneniyor";
  return (
    <Tooltip title={text}>
      <Box role="status" aria-label={text} sx={{ width: 9, height: 9, borderRadius: "50%", flexShrink: 0, mr: 0.5,
        bgcolor: live === "live" ? "success.main" : live === "connecting" ? "warning.main" : "text.disabled",
        boxShadow: live === "live" ? (t) => `0 0 0 3px ${t.palette.success.main}2e` : "none" }} />
    </Tooltip>
  );
}

function AccountMenu({ mobile }: { mobile: boolean }) {
  const nav = useNavigate();
  const { user, logout } = useAuth();
  const { resolved, toggle } = useThemeMode();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const go = (to: string) => { setAnchor(null); nav(to); };
  return (
    <>
      <IconButton onClick={(e) => setAnchor(e.currentTarget)} aria-label={`${initials(user?.fullName)}, hesap menüsü`} aria-haspopup="menu" sx={{ p: 0.5 }}>
        <Avatar sx={{ width: 34, height: 34, bgcolor: avatarColor(user?.fullName), color: "#fff", fontSize: 13, fontWeight: 700 }}>{initials(user?.fullName)}</Avatar>
      </IconButton>
      <Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)} slotProps={{ paper: { sx: { minWidth: 250 } } }}>
        <Box component="li" role="presentation" sx={{ px: 2, pt: 1, pb: 1.5 }}>
          <Typography sx={{ fontWeight: 700 }}>{user?.fullName}</Typography>
          <Typography variant="body2" color="text.secondary">{user?.email}</Typography>
          <Typography variant="caption" color="text.secondary">{roleLine(user?.role, user?.department)}</Typography>
        </Box>
        <Divider />
        <MenuItem onClick={() => go("/profile")}><ListItemIcon><PersonIcon fontSize="small" /></ListItemIcon>Profilim</MenuItem>
        <MenuItem onClick={() => go("/profile?tab=guvenlik")}><ListItemIcon><ShieldIcon fontSize="small" /></ListItemIcon>Güvenlik ve oturumlar</MenuItem>
        {mobile && <MenuItem onClick={() => { toggle(); setAnchor(null); }}><ListItemIcon>{resolved === "dark" ? <LightIcon fontSize="small" /> : <DarkIcon fontSize="small" />}</ListItemIcon>{resolved === "dark" ? "Aydınlık görünüm" : "Koyu görünüm"}</MenuItem>}
        <Divider />
        <MenuItem onClick={async () => { setAnchor(null); await logout(); nav("/login"); }}><ListItemIcon><LogoutIcon fontSize="small" /></ListItemIcon>Çıkış yap</MenuItem>
      </Menu>
    </>
  );
}

function NotificationBell() {
  const nav = useNavigate();
  const qc = useQueryClient();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);

  // 15 saniyede bir yeni bildirim var mı bak
  const notes = useQuery({
    queryKey: ["notifications"],
    queryFn: async () => (await api.get<{ unread: number; items: NotificationT[] }>("/api/notifications")).data,
    refetchInterval: 15000,
  });
  const refresh = () => qc.invalidateQueries({ queryKey: ["notifications"] });
  const read = useMutation({ mutationFn: (id: string) => api.post(`/api/notifications/${id}/read`), onSuccess: refresh });
  const readAll = useMutation({ mutationFn: () => api.post("/api/notifications/read-all"), onSuccess: refresh });

  const open = (n: NotificationT) => {
    if (!n.isRead) read.mutate(n.id);
    setAnchor(null);
    if (n.link) nav(n.link);
  };

  return (
    <>
      <Tooltip title="Bildirimler">
        <IconButton onClick={(e) => setAnchor(e.currentTarget)} aria-label={notes.data?.unread ? `Bildirimler, ${notes.data.unread} okunmamış` : "Bildirimler"}>
          <Badge badgeContent={notes.data?.unread || undefined} color="error" slotProps={{ badge: { "aria-hidden": true } as object }}><BellIcon /></Badge>
        </IconButton>
      </Tooltip>
      <Popover open={!!anchor} anchorEl={anchor} onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: "bottom", horizontal: "right" }} transformOrigin={{ vertical: "top", horizontal: "right" }}>
        <Box sx={{ width: { xs: "calc(100vw - 32px)", sm: 400 } }}>
          <Stack direction="row" sx={{ alignItems: "center", px: 2, py: 1.5 }}>
            <Typography sx={{ fontWeight: 700, flex: 1 }}>Bildirimler</Typography>
            <Button size="small" disabled={!notes.data?.unread} onClick={() => readAll.mutate()}>Tümünü okundu yap</Button>
          </Stack>
          <Divider />
          {notes.data && !notes.data.items.length && <EmptyState compact title="Yeni bildirim yok" body="Taleplerinizdeki gelişmeler burada görünür." />}
          <List dense disablePadding sx={{ maxHeight: 420, overflowY: "auto" }}>
            {notes.data?.items.map((n) => (
              <ListItemButton key={n.id} onClick={() => open(n)} sx={{ alignItems: "flex-start", bgcolor: n.isRead ? undefined : "action.hover" }}>
                <Box sx={{ width: 8, height: 8, borderRadius: "50%", bgcolor: n.isRead ? "transparent" : "primary.main", mt: 1, mr: 1.5, flexShrink: 0 }} />
                <ListItemText primary={n.title}
                  secondary={<>{n.body}<br />{timeAgo(n.createdAt)}</>}
                  slotProps={{ primary: { variant: "body2", sx: { fontWeight: n.isRead ? 400 : 600 } } }} />
              </ListItemButton>
            ))}
          </List>
        </Box>
      </Popover>
    </>
  );
}
