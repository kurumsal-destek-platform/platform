import { useEffect, useRef, useState, type FormEvent } from "react";
import { Link as RouterLink, useNavigate, useSearchParams } from "react-router-dom";
import { Alert, Box, Button, CircularProgress, Link, Stack, TextField, Typography } from "@mui/material";
import { takeReturn, useAuth } from "../auth";
import { api, errorMessage, type LoginResult } from "../api";
import { AuthShell, PasswordField, PasswordStrength } from "../components/AuthShell";
import { passwordOk } from "../password";
import MfaStep from "../components/MfaStep";

// ---------- Şirket kaydı ----------
export function RegisterPage() {
  const [f, setF] = useState({ companyName: "", fullName: "", email: "", password: "" });
  const [error, setError] = useState("");
  const [done, setDone] = useState("");
  const [busy, setBusy] = useState(false);
  const set = (k: keyof typeof f) => (v: string) => setF((p) => ({ ...p, [k]: v }));

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!passwordOk(f.password)) { setError("Şifre kurallarını sağlamıyor."); return; }
    setBusy(true); setError("");
    try {
      const r = await api.post<{ message: string }>("/api/auth/register", f);
      setDone(r.data.message);
    } catch (err) { setError(errorMessage(err)); } finally { setBusy(false); }
  };

  if (done)
    return (
      <AuthShell title="E-postanızı kontrol edin">
        <Alert severity="success" sx={{ mb: 2 }}>{done}</Alert>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          <b>{f.email}</b> adresine bir doğrulama bağlantısı gönderdik.
        </Typography>
        <Button fullWidth variant="outlined" component={RouterLink} to="/login">Giriş sayfasına dön</Button>
      </AuthShell>
    );

  return (
    <AuthShell title="Şirket hesabı oluşturun" subtitle="Siz yönetici olursunuz, ekibinizi sonra davet edersiniz.">
      <form onSubmit={submit}>
        <Stack spacing={2}>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label="Şirket adı" value={f.companyName} onChange={(e) => set("companyName")(e.target.value)} required fullWidth autoFocus />
          <TextField label="Ad soyad" value={f.fullName} onChange={(e) => set("fullName")(e.target.value)} required fullWidth autoComplete="name" />
          <TextField label="İş e-postası" type="email" value={f.email} onChange={(e) => set("email")(e.target.value)} required fullWidth autoComplete="email" />
          <PasswordField label="Şifre" value={f.password} onChange={set("password")} autoComplete="new-password" />
          <PasswordStrength password={f.password} />
          <Button type="submit" variant="contained" size="large" disabled={busy}>
            {busy ? <CircularProgress size={22} color="inherit" /> : "Hesap oluştur"}
          </Button>
          <Typography variant="body2" sx={{ textAlign: "center" }}>
            Zaten hesabınız var mı? <Link component={RouterLink} to="/login">Giriş yapın</Link>
          </Typography>
        </Stack>
      </form>
    </AuthShell>
  );
}

// ---------- Şifremi unuttum ----------
export function ForgotPasswordPage() {
  const [email, setEmail] = useState("");
  const [sent, setSent] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true); setError("");
    try {
      const r = await api.post<{ message: string }>("/api/auth/forgot-password", { email: email.trim() });
      setSent(r.data.message);
    } catch (err) { setError(errorMessage(err)); } finally { setBusy(false); }
  };

  return (
    <AuthShell title="Şifrenizi mi unuttunuz?" subtitle={sent ? undefined : "E-postanızı yazın, size sıfırlama bağlantısı gönderelim."}>
      {sent ? (
        <Stack spacing={2}>
          <Alert severity="success">{sent}</Alert>
          <Typography variant="body2" color="text.secondary">Bağlantı 30 dakika geçerlidir. Gelmediyse spam klasörüne bakın.</Typography>
          <Button variant="outlined" onClick={() => setSent("")}>Tekrar gönder</Button>
          <Button component={RouterLink} to="/login">Giriş sayfasına dön</Button>
        </Stack>
      ) : (
        <form onSubmit={submit}>
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}
            <TextField label="E-posta" type="email" value={email} onChange={(e) => setEmail(e.target.value)} required fullWidth autoFocus />
            <Button type="submit" variant="contained" size="large" disabled={busy}>
              {busy ? <CircularProgress size={22} color="inherit" /> : "Sıfırlama bağlantısı gönder"}
            </Button>
            <Button component={RouterLink} to="/login">Giriş sayfasına dön</Button>
          </Stack>
        </form>
      )}
    </AuthShell>
  );
}

// ---------- Şifre belirleme (sıfırlama + davet kabulü) ----------
export function SetPasswordPage({ mode }: { mode: "reset" | "invite" }) {
  const [params] = useSearchParams();
  const token = params.get("token") ?? "";
  const { refreshMe } = useAuth();
  const nav = useNavigate();
  const [info, setInfo] = useState<{ email: string; fullName: string; tenantName?: string } | null>(null);
  const [invalid, setInvalid] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [mfa, setMfa] = useState<string | null>(null);

  useEffect(() => {
    if (!token) { setInvalid("Bağlantıda token yok."); return; }
    api.post("/api/auth/check-token", { token })
      .then((r) => setInfo(r.data))
      .catch((err) => setInvalid(errorMessage(err)));
  }, [token]);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!passwordOk(password)) { setError("Şifre kurallarını sağlamıyor."); return; }
    if (password !== confirm) { setError("Şifreler eşleşmiyor."); return; }
    setBusy(true); setError("");
    try {
      const r = await api.post<LoginResult>("/api/auth/set-password", { token, password });
      if (r.data.mfaRequired) { setMfa(r.data.mfaToken); return; }   // MFA'sı açık hesapta şifre tek başına yetmez
      await refreshMe();
      nav("/");
    } catch (err) { setError(errorMessage(err)); } finally { setBusy(false); }
  };

  if (mfa) return <MfaStep token={mfa} remember={false} onDone={() => nav(takeReturn(), { replace: true })} onBack={() => nav("/login")} />;
  const title = mode === "invite" ? "Davete hoş geldiniz" : "Yeni şifre belirleyin";
  if (invalid)
    return (
      <AuthShell title={title}>
        <Alert severity="error" sx={{ mb: 2 }}>{invalid}</Alert>
        <Button fullWidth variant="contained" component={RouterLink} to={mode === "invite" ? "/login" : "/forgot-password"}>
          {mode === "invite" ? "Giriş sayfasına git" : "Yeni bağlantı iste"}
        </Button>
      </AuthShell>
    );
  if (!info) return <AuthShell title={title}><Box sx={{ textAlign: "center" }}><CircularProgress /></Box></AuthShell>;

  return (
    <AuthShell title={title}
      subtitle={mode === "invite"
        ? `${info.fullName}, ${info.tenantName ?? ""} sizi davet etti. Hesabınız için bir şifre belirleyin.`
        : `${info.email} hesabı için yeni şifrenizi girin.`}>
      <form onSubmit={submit}>
        <Stack spacing={2}>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label="E-posta" value={info.email} disabled fullWidth autoComplete="username" />
          <PasswordField label="Yeni şifre" value={password} onChange={setPassword} autoComplete="new-password" autoFocus />
          <PasswordStrength password={password} />
          <PasswordField label="Yeni şifre (tekrar)" value={confirm} onChange={setConfirm} autoComplete="new-password" />
          <Button type="submit" variant="contained" size="large" disabled={busy}>
            {busy ? <CircularProgress size={22} color="inherit" /> : mode === "invite" ? "Hesabı etkinleştir" : "Şifreyi kaydet"}
          </Button>
        </Stack>
      </form>
    </AuthShell>
  );
}

// ---------- E-posta doğrulama ----------
export function VerifyEmailPage() {
  const [params] = useSearchParams();
  const token = params.get("token") ?? "";
  const { refreshMe } = useAuth();
  const nav = useNavigate();
  const [error, setError] = useState("");
  const [mfa, setMfa] = useState<string | null>(null);
  const started = useRef(false); // token tek kullanımlık: StrictMode'da iki kez çağrılmasın

  useEffect(() => {
    if (started.current) return;
    started.current = true;
    if (!token) { setError("Bağlantıda token yok."); return; }
    api.post<LoginResult>("/api/auth/verify-email", { token })
      .then(async (r) => {
        if (r.data.mfaRequired) { setMfa(r.data.mfaToken); return; }
        await refreshMe(); nav("/", { replace: true });
      })
      .catch((err) => setError(errorMessage(err)));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token]);

  if (mfa) return <MfaStep token={mfa} remember={false} onDone={() => nav(takeReturn(), { replace: true })} onBack={() => nav("/login")} />;
  return (
    <AuthShell title="E-posta doğrulama">
      {error ? (
        <Stack spacing={2}>
          <Alert severity="error">{error}</Alert>
          <Typography variant="body2" color="text.secondary">Giriş sayfasında e-postanızı yazıp "Tekrar gönder" ile yeni bağlantı isteyebilirsiniz.</Typography>
          <Button variant="contained" component={RouterLink} to="/login">Giriş sayfasına git</Button>
        </Stack>
      ) : (
        <Box sx={{ textAlign: "center" }}><CircularProgress /><Typography sx={{ mt: 2 }}>Doğrulanıyor…</Typography></Box>
      )}
    </AuthShell>
  );
}
