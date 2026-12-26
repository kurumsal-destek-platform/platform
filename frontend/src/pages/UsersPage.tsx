import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Box, Button, Card, Chip, InputAdornment, Dialog, DialogActions, DialogContent, DialogTitle, IconButton, Menu, MenuItem,
  Autocomplete, Select, Snackbar, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography, type AutocompleteRenderInputParams,
} from "@mui/material";
import MoreIcon from "@mui/icons-material/MoreHoriz";
import PersonAddIcon from "@mui/icons-material/PersonAddOutlined";
import { useAuth } from "../auth";
import { api, errorMessage, timeAgo, type UserLite } from "../api";
import SearchIcon from "@mui/icons-material/Search";
import { visuallyHidden } from "@mui/utils";
import { Person } from "../components/common";
import { EmptyState, ErrorState, ListSkeleton, PageHeader } from "../components/ui";

const withLabel = (p: AutocompleteRenderInputParams, label: string) => ({ ...p.slotProps, htmlInput: { ...p.slotProps.htmlInput, "aria-label": label } });

const ROLES = [
  { key: "Employee", label: "Çalışan" },
  { key: "Agent", label: "Destek uzmanı" },
  { key: "Manager", label: "Yönetici" },
  { key: "Admin", label: "Admin" },
];

function StatusChip({ u }: { u: UserLite }) {
  if (!u.isActive) return <Chip size="small" label="Devre dışı" />;
  if (u.invited) return <Chip size="small" color="info" variant="outlined" label="Davet bekliyor" />;
  if (u.locked) return <Chip size="small" color="warning" label="Kilitli" />;
  return <Chip size="small" color="success" variant="outlined" label="Aktif" />;
}

export default function UsersPage() {
  const { user } = useAuth();
  const qc = useQueryClient();
  const isAdmin = user?.role === "Admin";
  const canManage = isAdmin || user?.role === "Manager";
  const areas = useQuery({ queryKey: ["expertiseAreas"], queryFn: async () => (await api.get<string[]>("/api/people/expertise-areas")).data });
  const depts = useQuery({ queryKey: ["departments"], queryFn: async () => (await api.get<string[]>("/api/users/departments")).data });
  const [toast, setToast] = useState("");
  const [inviteOpen, setInviteOpen] = useState(false);
  const [menu, setMenu] = useState<{ el: HTMLElement; u: UserLite } | null>(null);
  const [erase, setErase] = useState<UserLite | null>(null);

  const users = useQuery({
    queryKey: ["users", "all"],
    queryFn: async () => (await api.get<UserLite[]>("/api/users", { params: { all: true } })).data,
  });

  const act = useMutation({
    mutationFn: async (f: () => Promise<unknown>) => f(),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ["users"] }); },
    onError: (e) => setToast(errorMessage(e)),
  });
  const run = (f: () => Promise<unknown>, ok: string) => { setMenu(null); act.mutate(f, { onSuccess: () => setToast(ok) }); };

  const [q, setQ] = useState("");
  const [noMfa, setNoMfa] = useState(false);
  const active = (users.data ?? []).filter((u) => u.isActive);
  const withMfa = active.filter((u) => u.mfaEnabled || u.sso).length;
  const needle = q.trim().toLocaleLowerCase("tr-TR");
  const rows = (users.data ?? []).filter((u) => (!noMfa || (u.isActive && !u.mfaEnabled)) && (!needle || [u.fullName, u.email, u.department].some((x) => x?.toLocaleLowerCase("tr-TR").includes(needle))));

  const roleOptions = ROLES.filter((r) => isAdmin || r.key !== "Admin");

  return (
    <Box>
      <PageHeader title="Kullanıcılar" description={users.data ? `${active.length} etkin kullanıcı. ${withMfa} kişi iki adımlı doğrulama ya da kurumsal giriş kullanıyor.` : undefined}
        actions={<Button variant="contained" startIcon={<PersonAddIcon />} onClick={() => setInviteOpen(true)}>Kullanıcı davet et</Button>} />
      <ErrorState error={users.error} onRetry={() => users.refetch()} sx={{ mb: 2 }} />
      <Stack direction="row" sx={{ gap: 1.25, mb: 2, flexWrap: "wrap" }}>
        <TextField size="small" value={q} onChange={(e) => setQ(e.target.value)} placeholder="Ad, e-posta ya da departman ara" sx={{ flex: "1 1 240px", maxWidth: 380 }}
          slotProps={{ htmlInput: { "aria-label": "Kullanıcı ara" }, input: { startAdornment: <InputAdornment position="start"><SearchIcon fontSize="small" /></InputAdornment> } }} />
        <Chip label="Doğrulaması kapalı olanlar" onClick={() => setNoMfa((v) => !v)} color={noMfa ? "primary" : "default"} variant={noMfa ? "filled" : "outlined"} aria-pressed={noMfa} sx={{ height: 40 }} />
      </Stack>
      {users.isLoading && <ListSkeleton rows={7} />}
      {users.data && !rows.length && <Card><EmptyState title="Eşleşen kullanıcı yok" action={<Button onClick={() => { setQ(""); setNoMfa(false); }}>Süzgeci temizle</Button>} /></Card>}

      <Card role="region" aria-label="Kullanıcı tablosu" tabIndex={0} sx={{ position: "relative", overflowX: "auto", display: rows.length ? "block" : "none" }}>
      <Table size="small" sx={{ minWidth: 960 }} aria-label="Kullanıcılar">
        <TableHead>
          <TableRow>
            <TableCell>Kullanıcı</TableCell><TableCell>Rol</TableCell><TableCell>Departman</TableCell><TableCell>Uzmanlık</TableCell>
            <TableCell>Durum</TableCell><TableCell>İki adımlı</TableCell><TableCell>Son giriş</TableCell><TableCell width={48}><Box component="span" sx={visuallyHidden}>İşlemler</Box></TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {rows.map((u) => {
            const self = u.id === user?.id;
            const lockedRole = (u.role === "Admin" && !isAdmin) || self;
            return (
              <TableRow key={u.id} hover sx={{ bgcolor: u.isActive ? undefined : "action.hover" }}>
                <TableCell sx={{ minWidth: 190 }}><Person name={u.fullName} /><Typography variant="caption" color="text.secondary" component="div" sx={{ pl: 4 }}>{u.email}</Typography>{self && <Chip size="small" label="Siz" sx={{ ml: 1 }} />}</TableCell>
                <TableCell>
                  <Select size="small" variant="standard" value={u.role} disabled={lockedRole} inputProps={{ "aria-label": `${u.fullName}: rol` }}
                    onChange={(e) => run(() => api.put(`/api/users/${u.id}/role`, { role: e.target.value }), "Rol güncellendi")}>
                    {(lockedRole ? ROLES : roleOptions).map((r) => <MenuItem key={r.key} value={r.key}>{r.label}</MenuItem>)}
                  </Select>
                </TableCell>
                <TableCell sx={{ minWidth: 140 }}>
                  <Autocomplete size="small" freeSolo options={depts.data ?? []} value={u.department ?? ""} disabled={!canManage}
                    onChange={(_, v) => { if ((v ?? "") !== (u.department ?? "")) run(() => api.put(`/api/users/${u.id}/department`, { department: v || null }), "Departman güncellendi"); }}
                    renderInput={(p) => <TextField {...p} variant="standard" placeholder="Belirtilmemiş" slotProps={withLabel(p, `${u.fullName}: departman`)}
                      onBlur={(e) => { const v = e.target.value.trim(); if (v !== (u.department ?? "")) run(() => api.put(`/api/users/${u.id}/department`, { department: v || null }), "Departman güncellendi"); }} />} />
                </TableCell>
                <TableCell sx={{ minWidth: 180 }}>
                  {u.role === "Employee" ? <Typography variant="caption" color="text.secondary">—</Typography> : (
                    <Autocomplete multiple freeSolo size="small" options={areas.data ?? []} value={u.expertise ?? []} disabled={!canManage}
                      onChange={(_, v) => run(() => api.put(`/api/users/${u.id}/expertise`, { expertise: v }), "Uzmanlık alanları güncellendi")}
                      renderInput={(p) => <TextField {...p} variant="standard" slotProps={withLabel(p, `${u.fullName}: uzmanlık alanları`)} placeholder={(u.expertise ?? []).length ? "" : "Ekle…"} />} />
                  )}
                </TableCell>
                <TableCell><StatusChip u={u} /></TableCell>
                <TableCell>{u.mfaEnabled ? <Chip size="small" color="success" variant="outlined" label="Açık" /> : <Typography variant="body2" color="text.secondary">Kapalı</Typography>}{u.sso && <Typography variant="caption" color="text.secondary" component="div">Kurumsal giriş</Typography>}</TableCell>
                <TableCell>{u.lastLoginAt ? timeAgo(u.lastLoginAt) : "—"}</TableCell>
                <TableCell>
                  {!self && <IconButton size="small" aria-label={`${u.fullName} için işlemler`} onClick={(e) => setMenu({ el: e.currentTarget, u })}><MoreIcon fontSize="small" /></IconButton>}
                </TableCell>
              </TableRow>
            );
          })}
        </TableBody>
      </Table>
      </Card>

      <Menu anchorEl={menu?.el} open={!!menu} onClose={() => setMenu(null)}>
        {menu?.u.invited && menu.u.isActive && (
          <MenuItem onClick={() => run(() => api.post(`/api/users/${menu.u.id}/resend-invite`), "Davet tekrar gönderildi")}>Daveti tekrar gönder</MenuItem>
        )}
        {menu?.u.locked && (
          <MenuItem onClick={() => run(() => api.post(`/api/users/${menu.u.id}/unlock`), "Kilit kaldırıldı")}>Kilidi kaldır</MenuItem>
        )}
        {menu?.u.mfaEnabled && isAdmin && (
          <MenuItem onClick={() => run(() => api.post(`/api/users/${menu.u.id}/mfa/reset`), "İki adımlı doğrulama sıfırlandı; kişi yeniden kuracak")}>İki adımlı doğrulamayı sıfırla</MenuItem>
        )}
        {menu && isAdmin && (
          <MenuItem sx={{ color: "error.main" }} onClick={() => { setErase(menu.u); setMenu(null); }}>Kişisel veriyi sil (KVKK)…</MenuItem>
        )}
        {menu && (
          <MenuItem sx={{ color: menu.u.isActive ? "error.main" : undefined }}
            onClick={() => run(() => api.put(`/api/users/${menu.u.id}/active`, { isActive: !menu.u.isActive }),
              menu.u.isActive ? "Kullanıcı devre dışı bırakıldı" : "Kullanıcı etkinleştirildi")}>
            {menu.u.isActive ? "Devre dışı bırak" : "Etkinleştir"}
          </MenuItem>
        )}
      </Menu>

      <InviteDialog open={inviteOpen} roles={roleOptions} onClose={() => setInviteOpen(false)}
        onDone={(email) => { setInviteOpen(false); setToast(`${email} adresine davet gönderildi`); qc.invalidateQueries({ queryKey: ["users"] }); }} />
      <EraseDialog user={erase} onClose={() => setErase(null)}
        onDone={(msg) => { setErase(null); setToast(msg); qc.invalidateQueries({ queryKey: ["users"] }); }} />
      <Snackbar open={!!toast} autoHideDuration={3500} onClose={() => setToast("")} message={toast} />
    </Box>
  );
}

// KVKK: ayrılan çalışanın kişisel verisini sil. Geri alınamaz → adını yazarak onaylatılır.
function EraseDialog({ user, onClose, onDone }: { user: UserLite | null; onClose: () => void; onDone: (msg: string) => void }) {
  const [typed, setTyped] = useState("");
  const [error, setError] = useState("");
  const m = useMutation({
    mutationFn: async () => (await api.post<{ message: string }>(`/api/privacy/users/${user!.id}/anonymize`)).data,
    onSuccess: (d) => { setTyped(""); setError(""); onDone(d.message); },
    onError: (e) => setError(errorMessage(e)),
  });
  const close = () => { setTyped(""); setError(""); onClose(); };
  const ok = !!user && typed.trim().toLocaleLowerCase("tr-TR") === user.fullName.trim().toLocaleLowerCase("tr-TR");
  return (
    <Dialog open={!!user} onClose={close} fullWidth maxWidth="xs">
      <DialogTitle>Kişisel veriyi sil</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {error && <Alert severity="error">{error}</Alert>}
          <Alert severity="warning">
            <b>{user?.fullName}</b> kullanıcısının adı, e-postası ve şifresi kalıcı olarak silinir, oturumları kapanır.
            Açtığı talepler ve istatistikler "Silinmiş kullanıcı" adıyla korunur. <b>Bu işlem geri alınamaz.</b>
          </Alert>
          <TextField label="Onaylamak için kişinin adını yazın" value={typed} onChange={(e) => setTyped(e.target.value)}
            placeholder={user?.fullName} autoFocus />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>Vazgeç</Button>
        <Button color="error" variant="contained" disabled={!ok || m.isPending} onClick={() => m.mutate()}>Kalıcı olarak sil</Button>
      </DialogActions>
    </Dialog>
  );
}

function InviteDialog({ open, roles, onClose, onDone }: {
  open: boolean; roles: { key: string; label: string }[]; onClose: () => void; onDone: (email: string) => void;
}) {
  const [f, setF] = useState({ fullName: "", email: "", role: "Employee", department: "" });
  const [error, setError] = useState("");
  const m = useMutation({
    mutationFn: async () => api.post("/api/users/invite", f),
    onSuccess: () => { onDone(f.email); setF({ fullName: "", email: "", role: "Employee", department: "" }); setError(""); },
    onError: (e) => setError(errorMessage(e)),
  });
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>Kullanıcı davet et</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label="Ad soyad" value={f.fullName} onChange={(e) => setF({ ...f, fullName: e.target.value })} autoFocus />
          <TextField label="E-posta" type="email" value={f.email} onChange={(e) => setF({ ...f, email: e.target.value })} />
          <TextField label="Departman" value={f.department} onChange={(e) => setF({ ...f, department: e.target.value })} placeholder="Örn. Muhasebe" />
          <TextField select label="Rol" value={f.role} onChange={(e) => setF({ ...f, role: e.target.value })}>
            {roles.map((r) => <MenuItem key={r.key} value={r.key}>{r.label}</MenuItem>)}
          </TextField>
          <Typography variant="caption" color="text.secondary">
            Kişiye 7 gün geçerli bir bağlantı gider; bağlantıyla kendi şifresini belirler.
          </Typography>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Vazgeç</Button>
        <Button variant="contained" disabled={m.isPending || !f.fullName || !f.email} onClick={() => m.mutate()}>Davet gönder</Button>
      </DialogActions>
    </Dialog>
  );
}
