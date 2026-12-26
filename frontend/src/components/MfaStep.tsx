import { useState } from "react";
import { Alert, Button, CircularProgress, Link, Stack, TextField } from "@mui/material";
import { useAuth } from "../auth";
import { api, errorCode, errorMessage } from "../api";
import { AuthShell } from "./AuthShell";
import CodeInput from "./CodeInput";

// Girişin ikinci adımı: uygulama kodu ya da kurtarma kodu
export default function MfaStep({ token, remember, onBack, onDone }: {
  token: string; remember: boolean; onBack: (message?: string) => void; onDone?: () => void;
}) {
  const { refreshMe } = useAuth();
  const [code, setCode] = useState("");
  const [recovery, setRecovery] = useState("");
  const [useRecovery, setUseRecovery] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const send = async (body: { code?: string; recoveryCode?: string }) => {
    setBusy(true); setError("");
    try {
      await api.post("/api/auth/login/mfa", { mfaToken: token, rememberMe: remember, ...body });
      await refreshMe();   // giriş sayfası kullanıcıyı görünce doğru yere yönlendirir
      onDone?.();
    } catch (err) {
      const c = errorCode(err);
      if (c === "mfa_expired" || c === "locked") { onBack(errorMessage(err)); return; }
      setError(errorMessage(err)); setCode("");
    } finally { setBusy(false); }
  };

  return (
    <AuthShell title="İkinci adım" subtitle={useRecovery ? "Kurulumda kaydettiğiniz kodlardan birini yazın. Her kod bir kez kullanılır." : "Telefonunuzdaki doğrulama uygulamasında görünen 6 haneli kodu yazın."}>
      <Stack spacing={2.5}>
        {error && <Alert severity="error">{error}</Alert>}
        {useRecovery ? (
          <form onSubmit={(e) => { e.preventDefault(); send({ recoveryCode: recovery.trim() }); }}>
            <Stack spacing={2}>
              <TextField label="Kurtarma kodu" value={recovery} onChange={(e) => setRecovery(e.target.value)} autoFocus required autoComplete="off" slotProps={{ htmlInput: { spellCheck: false, autoCapitalize: "off" } }} />
              <Button type="submit" variant="contained" size="large" disabled={busy || !recovery.trim()}>Giriş yap</Button>
            </Stack>
          </form>
        ) : <CodeInput value={code} onChange={setCode} onComplete={(c) => send({ code: c })} disabled={busy} error={!!error} />}
        {busy && <CircularProgress size={22} aria-label="Kod doğrulanıyor" />}
        <Stack direction="row" sx={{ gap: 2, flexWrap: "wrap" }}>
          <Link component="button" type="button" variant="body2" onClick={() => { setUseRecovery((u) => !u); setError(""); }}>{useRecovery ? "Uygulama kodu kullan" : "Kurtarma kodu kullan"}</Link>
          <Link component="button" type="button" variant="body2" onClick={() => onBack()}>Başka hesapla giriş yap</Link>
        </Stack>
      </Stack>
    </AuthShell>
  );
}
