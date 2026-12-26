import { useState, type FormEvent } from "react";
import { useNavigate } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Divider, Stack, Typography, useMediaQuery, useTheme,
} from "@mui/material";
import ShieldIcon from "@mui/icons-material/SecurityOutlined";
import DevicesIcon from "@mui/icons-material/DevicesOutlined";
import KeyIcon from "@mui/icons-material/KeyOutlined";
import { useAuth } from "../auth";
import { api, errorMessage, timeAgo, type SessionT } from "../api";
import { passwordOk } from "../password";
import { PasswordField, PasswordStrength } from "./AuthShell";
import CodeInput from "./CodeInput";
import MfaSetup, { RecoveryCodes } from "./MfaSetup";
import { ErrorState, ListSkeleton, Section } from "./ui";

// Profil > Güvenlik: iki adımlı doğrulama
export function MfaCard() {
  const { user, refreshMe } = useAuth();
  const phone = useMediaQuery(useTheme().breakpoints.down("sm"));
  const [mode, setMode] = useState<null | "setup" | "codes" | "off">(null);
  const [locked, setLocked] = useState(false);   // kurtarma kodları kaydedilmeden pencere kapanmaz
  const on = !!user?.mfaEnabled;
  const close = () => { if (!locked) setMode(null); };
  return (
    <>
      <Section icon={<ShieldIcon />} title="İki adımlı doğrulama" hint="Şifreniz ele geçse bile telefonunuz olmadan hesabınıza girilemez."
        action={<Chip size="small" color={on ? "success" : "warning"} label={on ? "Açık" : "Kapalı"} />}>
        {on ? (
          <Stack direction="row" spacing={1} sx={{ flexWrap: "wrap", rowGap: 1 }}>
            <Button variant="outlined" onClick={() => setMode("codes")}>Kurtarma kodlarını yenile</Button>
            <Button color="error" disabled={user?.tenantRequiresMfa} onClick={() => setMode("off")}>Kapat</Button>
            {user?.tenantRequiresMfa && <Typography variant="body2" color="text.secondary" sx={{ alignSelf: "center" }}>Şirketiniz zorunlu tuttuğu için kapatılamaz.</Typography>}
          </Stack>
        ) : <Button variant="contained" onClick={() => setMode("setup")}>İki adımlı doğrulamayı aç</Button>}
      </Section>
      <Dialog open={mode === "setup"} onClose={(_, r) => { if (r === "escapeKeyDown") close(); }} fullWidth maxWidth="xs" fullScreen={phone} aria-labelledby="mfa-baslik">
        <DialogTitle id="mfa-baslik">{locked ? "Kurtarma kodlarınız" : "İki adımlı doğrulamayı aç"}</DialogTitle>
        <DialogContent>{mode === "setup" && <MfaSetup onLock={setLocked} onDone={async () => { setMode(null); await refreshMe(); }} />}</DialogContent>
        {!locked && <DialogActions><Button onClick={close}>Vazgeç</Button></DialogActions>}
      </Dialog>
      {mode === "codes" && <RenewCodes phone={phone} onClose={() => setMode(null)} />}
      {mode === "off" && <DisableMfa phone={phone} onClose={() => setMode(null)} onDone={async () => { setMode(null); await refreshMe(); }} />}
    </>
  );
}

function RenewCodes({ phone, onClose }: { phone: boolean; onClose: () => void }) {
  const [code, setCode] = useState("");
  const m = useMutation({
    mutationFn: async (c: string) => (await api.post<{ recoveryCodes: string[] }>("/api/auth/mfa/recovery-codes", { code: c })).data.recoveryCodes,
    onError: () => setCode(""),
  });
  return (
    <Dialog open fullWidth maxWidth="xs" fullScreen={phone} onClose={() => { if (!m.data) onClose(); }} aria-labelledby="kod-baslik">
      <DialogTitle id="kod-baslik">Kurtarma kodlarını yenile</DialogTitle>
      <DialogContent>
        {m.data ? <RecoveryCodes codes={m.data} onDone={onClose} /> : (
          <Stack spacing={2}>
            <Typography variant="body2" color="text.secondary">Yeni kodlar üretilince eskileri geçersiz olur. Devam etmek için uygulamanızdaki kodu yazın.</Typography>
            {m.error && <Alert severity="error">{errorMessage(m.error)}</Alert>}
            <CodeInput value={code} onChange={setCode} onComplete={(c) => m.mutate(c)} disabled={m.isPending} error={!!m.error} />
          </Stack>
        )}
      </DialogContent>
      {!m.data && <DialogActions><Button onClick={onClose}>Vazgeç</Button></DialogActions>}
    </Dialog>
  );
}

function DisableMfa({ phone, onClose, onDone }: { phone: boolean; onClose: () => void; onDone: () => void }) {
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const m = useMutation({ mutationFn: async () => api.post("/api/auth/mfa/disable", { password, code }), onSuccess: onDone, onError: () => setCode("") });
  return (
    <Dialog open fullWidth maxWidth="xs" fullScreen={phone} onClose={onClose} aria-labelledby="kapat-baslik">
      <DialogTitle id="kapat-baslik">İki adımlı doğrulamayı kapat</DialogTitle>
      <DialogContent>
        <Stack component="form" id="mfa-kapat" spacing={2} sx={{ pt: 1 }} onSubmit={(e: FormEvent) => { e.preventDefault(); m.mutate(); }}>
          <Alert severity="warning">Kapatırsanız hesabınızı sadece şifreniz korur.</Alert>
          {m.error && <Alert severity="error">{errorMessage(m.error)}</Alert>}
          <PasswordField label="Şifreniz" value={password} onChange={setPassword} autoComplete="current-password" autoFocus />
          <CodeInput value={code} onChange={setCode} disabled={m.isPending} error={!!m.error} autoFocus={false} label="Uygulamadaki kod" />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Vazgeç</Button>
        <Button type="submit" form="mfa-kapat" color="error" variant="contained" disabled={!password || code.length !== 6 || m.isPending}>Kapat</Button>
      </DialogActions>
    </Dialog>
  );
}

export function PasswordCard() {
  const { refreshMe } = useAuth();
  const [cur, setCur] = useState("");
  const [next, setNext] = useState("");
  const [confirm, setConfirm] = useState("");
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const change = async (e: FormEvent) => {
    e.preventDefault();
    if (!passwordOk(next)) { setMsg({ ok: false, text: "Yeni şifre kuralları karşılamıyor." }); return; }
    if (next !== confirm) { setMsg({ ok: false, text: "Yeni şifreler eşleşmiyor." }); return; }
    setBusy(true); setMsg(null);
    try {
      await api.post("/api/auth/change-password", { currentPassword: cur, newPassword: next });
      await refreshMe();
      setCur(""); setNext(""); setConfirm("");
      setMsg({ ok: true, text: "Şifreniz değişti. Diğer cihazlardaki oturumlar kapatıldı." });
    } catch (err) { setMsg({ ok: false, text: errorMessage(err) }); } finally { setBusy(false); }
  };
  return (
    <Section icon={<KeyIcon />} title="Şifre">
      <form onSubmit={change}>
        <Stack spacing={2} sx={{ maxWidth: 420 }}>
          {msg && <Alert severity={msg.ok ? "success" : "error"}>{msg.text}</Alert>}
          <PasswordField label="Mevcut şifre" value={cur} onChange={setCur} autoComplete="current-password" />
          <PasswordField label="Yeni şifre" value={next} onChange={setNext} autoComplete="new-password" />
          {next && <PasswordStrength password={next} />}
          <PasswordField label="Yeni şifre (tekrar)" value={confirm} onChange={setConfirm} autoComplete="new-password" />
          <Box><Button type="submit" variant="outlined" disabled={busy}>Şifreyi değiştir</Button></Box>
        </Stack>
      </form>
    </Section>
  );
}

export function SessionsCard() {
  const { logout } = useAuth();
  const nav = useNavigate();
  const qc = useQueryClient();
  const [confirm, setConfirm] = useState(false);
  const q = useQuery({ queryKey: ["sessions"], queryFn: async () => (await api.get<SessionT[]>("/api/auth/sessions")).data });
  const end = useMutation({ mutationFn: async (id: string) => api.delete(`/api/auth/sessions/${id}`), onSuccess: () => qc.invalidateQueries({ queryKey: ["sessions"] }) });
  const all = useMutation({ mutationFn: async () => { await api.post("/api/auth/logout-all").catch(() => {}); await logout(); nav("/login"); } });
  return (
    <Section icon={<DevicesIcon />} title="Açık oturumlar" hint="Tanımadığınız bir cihaz görürseniz kapatın ve şifrenizi değiştirin.">
      {q.isLoading && <ListSkeleton rows={2} />}
      <ErrorState error={q.error ?? end.error} onRetry={() => q.refetch()} />
      <Stack component="ul" divider={<Divider component="li" aria-hidden />} sx={{ m: 0, p: 0, listStyle: "none" }}>
        {q.data?.map((s) => (
          <Stack key={s.id} component="li" direction="row" spacing={1.5} sx={{ alignItems: "center", py: 1.25 }}>
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <Typography component="div" variant="body2" sx={{ fontWeight: 600 }}>{s.device}{s.current && <Chip size="small" color="success" label="Bu cihaz" sx={{ ml: 1 }} />}</Typography>
              <Typography variant="caption" color="text.secondary">{s.ip} · son kullanım {timeAgo(s.lastUsedAt)} · açılış {new Date(s.createdAt).toLocaleDateString("tr-TR")}</Typography>
            </Box>
            {!s.current && <Button size="small" disabled={end.isPending} onClick={() => end.mutate(s.id)} aria-label={`${s.device} oturumunu kapat`}>Kapat</Button>}
          </Stack>
        ))}
      </Stack>
      <Box sx={{ mt: 1.5 }}><Button color="error" variant="outlined" onClick={() => setConfirm(true)}>Tüm cihazlardan çıkış yap</Button></Box>
      <Dialog open={confirm} onClose={() => setConfirm(false)} maxWidth="xs">
        <DialogTitle>Tüm cihazlardan çıkılsın mı?</DialogTitle>
        <DialogContent><Typography variant="body2">Bu cihaz dahil bütün oturumlar kapanır. Yeniden giriş yapmanız gerekir.</Typography></DialogContent>
        <DialogActions><Button onClick={() => setConfirm(false)}>Vazgeç</Button><Button color="error" variant="contained" disabled={all.isPending} onClick={() => all.mutate()}>Çıkış yap</Button></DialogActions>
      </Dialog>
    </Section>
  );
}
