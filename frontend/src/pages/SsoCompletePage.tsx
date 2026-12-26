import { useEffect } from "react";
import { useNavigate } from "react-router-dom";
import { Box, CircularProgress, Typography } from "@mui/material";
import { takeReturn, useAuth } from "../auth";
import { AuthShell } from "../components/AuthShell";

// Kimlik sağlayıcıdan dönüş: çerezler sunucuda yazıldı, burada kullanıcı bilgisi alınır
export default function SsoCompletePage() {
  const { refreshMe } = useAuth();
  const nav = useNavigate();
  useEffect(() => {
    refreshMe().then((u) => nav(u ? takeReturn() : "/login?sso_error=state", { replace: true }));
  }, []);   // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <AuthShell title="Giriş tamamlanıyor">
      <Box sx={{ textAlign: "center", py: 3 }}><CircularProgress aria-hidden /><Typography role="status" sx={{ mt: 2 }}>Hesabınız hazırlanıyor…</Typography></Box>
    </AuthShell>
  );
}
