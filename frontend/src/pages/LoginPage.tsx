import { useEffect, useState, type FormEvent } from "react";
import { Link as RouterLink, Navigate, useSearchParams } from "react-router-dom";
import {
  Alert, Box, Button, Checkbox, Chip, CircularProgress, Collapse, Divider, FormControlLabel, Link, Stack, TextField, Typography,
} from "@mui/material";
import KeyIcon from "@mui/icons-material/KeyOutlined";
import { takeReturn, useAuth } from "../auth";
import { api, errorCode, errorMessage } from "../api";
import { msErrorText, ssoErrorText, type SsoDiscover } from "../sso";
import SchoolSignIn from "../components/SchoolSignIn";
import { AuthShell, PasswordField } from "../components/AuthShell";
import MfaStep from "../components/MfaStep";

const DEMO = [
  { email: "yonetici@anka.com", label: "Zeynep, yönetici" },
  { email: "ali@anka.com", label: "Ali, IT (ağ)" },
  { email: "ayse@anka.com", label: "Ayşe, IT (e-posta)" },
  { email: "selin@anka.com", label: "Selin, çalışan" },
  { email: "admin@anka.com", label: "Kerem, admin" },
  { email: "yonetici@mavi.com", label: "Mavi yöneticisi" },
];

export default function LoginPage() {
  const { user, login } = useAuth();
  const [params, setParams] = useSearchParams();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [remember, setRemember] = useState(true);
  const [error, setError] = useState(() => ssoErrorText(params.get("sso_error")) || msErrorText(params.get("ms_error")));
  // Microsoft hesabıyla girildi ama çalışma alanı yok: "aç / katıl" seçimini hemen göster
  const [chooser, setChooser] = useState(() => params.get("ms_error") === "no_account");
  const [code, setCode] = useState<string>();
  const [info, setInfo] = useState("");
  const [busy, setBusy] = useState(false);
  const [showDemo, setShowDemo] = useState(false);
  const [sso, setSso] = useState<SsoDiscover | null>(null);
  const [mfa, setMfa] = useState<string | null>(null);

  // Adres çubuğunda hata kodu kalmasın (yenileyince tekrar görünmesin)
  useEffect(() => { if (params.has("sso_error") || params.has("ms_error")) setParams({}, { replace: true }); }, []);   // eslint-disable-line react-hooks/exhaustive-deps

  // E-postanın alan adına göre şirketin kurumsal girişi var mı?
  const domain = /^[^\s@]+@([^\s@]+\.[^\s@]{2,})$/.exec(email.trim())?.[1]?.toLowerCase();
  useEffect(() => {
    setSso(null);
    if (!domain) return;
    let live = true;
    const t = setTimeout(() => {
      api.get<SsoDiscover>("/api/auth/sso/discover", { params: { email: email.trim() } }).then((r) => { if (live) setSso(r.data); }).catch(() => { /* şifreyle giriş açık kalır */ });
    }, 350);
    return () => { live = false; clearTimeout(t); };
  }, [domain]);   // eslint-disable-line react-hooks/exhaustive-deps

  if (user) return <Navigate to={user.mfaSetupRequired ? "/mfa-setup" : takeReturn()} replace />;
  if (mfa) return <MfaStep token={mfa} remember={remember} onBack={(m) => { setMfa(null); setPassword(""); setError(m ?? ""); }} />;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (sso?.sso && sso.required) { startSso(); return; }
    setBusy(true); setError(""); setInfo(""); setCode(undefined);
    try {
      const r = await login(email.trim(), password, remember);
      if (r.mfaRequired) setMfa(r.mfaToken);
    } catch (err) {
      setError(errorMessage(err));
      setCode(errorCode(err));
      if (errorCode(err) === "sso_required") setSso({ sso: true, required: true, provider: sso?.provider ?? "entra" });
    } finally { setBusy(false); }
  };
  const startSso = () => { window.location.href = `/api/auth/sso/start?email=${encodeURIComponent(email.trim())}&remember=${remember}`; };
  const resend = async () => {
    try {
      const r = await api.post<{ message: string }>("/api/auth/resend-verification", { email: email.trim() });
      setError(""); setInfo(r.data.message);
    } catch (err) { setError(errorMessage(err)); }
  };
  const onlySso = !!sso?.sso && sso.required;

  return (
    <AuthShell title="Hesabınıza giriş yapın" subtitle="Şirket e-postanızla devam edin.">
      <form onSubmit={submit}>
        <Stack spacing={2}>
          {error && (
            <Alert severity={code === "locked" ? "warning" : "error"}
              action={code === "unverified"
                ? <Button color="inherit" size="small" onClick={resend}>Tekrar gönder</Button>
                : code === "locked" ? <Button color="inherit" size="small" component={RouterLink} to="/forgot-password">Sıfırla</Button> : undefined}>
              {error}
            </Alert>
          )}
          {info && <Alert severity="success">{info}</Alert>}
          <TextField label="E-posta" type="email" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="username" autoFocus required fullWidth />
          {!onlySso && <PasswordField label="Şifre" value={password} onChange={setPassword} autoComplete="current-password" />}
          <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", flexWrap: "wrap" }}>
            <FormControlLabel control={<Checkbox size="small" checked={remember} onChange={(e) => setRemember(e.target.checked)} />} label={<Typography variant="body2">Beni hatırla</Typography>} />
            {!onlySso && <Link component={RouterLink} to="/forgot-password" variant="body2">Şifremi unuttum</Link>}
          </Stack>
          {onlySso && <Typography variant="body2" color="text.secondary">Şirketiniz kurumsal hesapla giriş istiyor. Ayrı bir şifre gerekmez.</Typography>}
          {!onlySso && (
            <Button type="submit" variant="contained" size="large" disabled={busy}>
              {busy ? <CircularProgress size={22} color="inherit" aria-label="Giriş yapılıyor" /> : "Giriş yap"}
            </Button>
          )}
          {sso?.sso && (<>
            {!onlySso && <Divider><Typography variant="caption" color="text.secondary">ya da</Typography></Divider>}
            <SsoButton provider={sso.provider} onClick={startSso} />
          </>)}
          <SchoolSignIn remember={remember} openChooser={chooser} onChooserClosed={() => setChooser(false)} />
          <Typography variant="body2" sx={{ textAlign: "center" }}>
            Şirketiniz kayıtlı değil mi? <Link component={RouterLink} to="/register">Şirket hesabı oluştur</Link>
          </Typography>
        </Stack>
      </form>

      <Box sx={{ mt: 3, pt: 2, borderTop: 1, borderColor: "divider" }}>
        <Link component="button" type="button" variant="body2" onClick={() => setShowDemo((s) => !s)} aria-expanded={showDemo}>{showDemo ? "Demo hesaplarını gizle" : "Demo hesapları"}</Link>
        <Collapse in={showDemo} unmountOnExit>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>Hepsinin şifresi: Demo123!</Typography>
          <Stack direction="row" sx={{ flexWrap: "wrap", gap: 1, mt: 1 }}>
            {DEMO.map((d) => <Chip key={d.email} label={d.label} size="small" onClick={() => { setEmail(d.email); setPassword("Demo123!"); }} />)}
          </Stack>
        </Collapse>
      </Box>
    </AuthShell>
  );
}

// Microsoft'un marka kuralı: beyaz zemin, #8C8C8C çerçeve, #5E5E5E yazı, renkli logo, "Microsoft ile oturum aç" metni; renk ve logo değiştirilmez
function SsoButton({ provider, onClick }: { provider: string; onClick: () => void }) {
  if (provider !== "entra") return <Button variant="outlined" size="large" startIcon={<KeyIcon />} onClick={onClick}>Kurumsal hesapla giriş yap</Button>;
  return (
    <Button onClick={onClick} size="large" sx={{ bgcolor: "#fff", color: "#5e5e5e", border: "1px solid #8c8c8c", borderRadius: 0, height: 41, fontSize: 15, fontFamily: "'Segoe UI', sans-serif", "&:hover": { bgcolor: "#f3f3f3" } }}>
      <Box component="svg" viewBox="0 0 21 21" sx={{ width: 21, height: 21, mr: 1.5 }} aria-hidden>
        <rect x="1" y="1" width="9" height="9" fill="#f25022" /><rect x="11" y="1" width="9" height="9" fill="#7fba00" />
        <rect x="1" y="11" width="9" height="9" fill="#00a4ef" /><rect x="11" y="11" width="9" height="9" fill="#ffb900" />
      </Box>
      Microsoft ile giriş yap
    </Button>
  );
}
