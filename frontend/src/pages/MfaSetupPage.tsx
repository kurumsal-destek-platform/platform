import { Navigate, useNavigate } from "react-router-dom";
import { Alert, Button } from "@mui/material";
import { takeReturn, useAuth } from "../auth";
import MfaSetup from "../components/MfaSetup";
import { AuthShell } from "../components/AuthShell";

// Şirket iki adımlı doğrulamayı zorunlu tuttuysa ilk girişte açılan kurulum
export default function MfaSetupPage() {
  const { user, refreshMe, logout } = useAuth();
  const nav = useNavigate();
  if (user && !user.mfaSetupRequired) return <Navigate to="/" replace />;
  return (
    <AuthShell title="İki adımlı doğrulamayı kurun" subtitle="Şirketiniz bütün hesaplarda iki adımlı doğrulama istiyor. Kurulum bir iki dakika sürer.">
      <Alert severity="info" sx={{ mb: 2.5 }}>Girişte şifrenize ek olarak telefonunuzdaki uygulamanın ürettiği kodu yazacaksınız.</Alert>
      <MfaSetup onDone={async () => { const to = takeReturn(); await refreshMe(); nav(to, { replace: true }); }} />
      <Button sx={{ mt: 3 }} color="inherit" onClick={async () => { await logout(); nav("/login"); }}>Çıkış yap</Button>
    </AuthShell>
  );
}
