import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { Navigate, useLocation } from "react-router-dom";
import { useQueryClient } from "@tanstack/react-query";
import { Box, Button, CircularProgress, Typography } from "@mui/material";
import { api, errorStatus, isSessionEnd, mayHaveSession, onAuthEvent, type LoginResult, type Me } from "./api";
import { useThemeMode } from "./theme";

interface AuthCtx {
  user: Me | null;
  login: (email: string, password: string, remember?: boolean) => Promise<LoginResult>;
  setSession: (user: Me) => void;
  refreshMe: () => Promise<Me | null>;
  logout: () => Promise<void>;
}

const Ctx = createContext<AuthCtx>(null!);
export const useAuth = () => useContext(Ctx);

// Giriş sonrası dönülecek adres (ör. e-postadaki onay bağlantısı). Sadece uygulama içi yollar kabul edilir.
const RETURN_KEY = "kdp_return";
export const safePath = (p?: string | null) => (p && /^\/(?![/\\])/.test(p) && !p.startsWith("/login") ? p : null);
export const rememberReturn = (p: string) => { try { if (safePath(p)) sessionStorage.setItem(RETURN_KEY, p); } catch { /* yok say */ } };
export const takeReturn = () => {
  try { const p = sessionStorage.getItem(RETURN_KEY); sessionStorage.removeItem(RETURN_KEY); return safePath(p) ?? "/"; } catch { return "/"; }
};

export function AuthProvider({ children }: { children: ReactNode }) {
  const qc = useQueryClient();
  const [user, setUser] = useState<Me | null>(null);
  const [loading, setLoading] = useState(mayHaveSession);
  const [unreachable, setUnreachable] = useState(false);
  const { apply, setSaver } = useThemeMode();
  const pending = useRef<Record<string, string>>({});
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);

  // Tema hesaba bağlı: giriş yapınca kullanıcının seçtiği tema gelir, her değişiklik hesaba kaydedilir
  // (renk seçici sürüklenirken art arda istek gitmesin diye kısa bekleyip tek seferde gönderilir).
  // Çıkışta herkesin gördüğü varsayılan ESENN temasına dönülür.
  useEffect(() => {
    if (loading) return;
    if (!user) { setSaver(null); apply(null, null); return; }
    apply(user.themeColor, user.themeMode);
    setSaver((p) => {
      Object.assign(pending.current, p);
      clearTimeout(timer.current);
      timer.current = setTimeout(() => {
        const body = pending.current; pending.current = {};
        api.put("/api/auth/me/appearance", body).catch(() => { /* çevrimdışıysa bu cihazda kalır */ });
      }, 600);
    });
  }, [user?.id, loading]);   // eslint-disable-line react-hooks/exhaustive-deps

  const refreshMe = useCallback(async () => {
    try { const u = (await api.get<Me>("/api/auth/me")).data; setUser(u); return u; } catch { return null; }
  }, []);

  // Sayfa yenilenince oturum çerezi varsa kullanıcı geri gelir (süresi dolduysa api.ts sessizce yeniler)
  // Sunucu o an yanıt veremiyorsa oturum bitmiş sayılmaz: giriş ekranı yerine "tekrar dene" gösterilir
  const start = useCallback(async () => {
    setLoading(true); setUnreachable(false);
    try { setUser((await api.get<Me>("/api/auth/me")).data); }
    catch (e) { setUnreachable(!isSessionEnd(errorStatus(e))); }
    finally { setLoading(false); }
  }, []);
  useEffect(() => {
    if (mayHaveSession()) start();
    return onAuthEvent((e) => {
      if (e === "expired") { setUser(null); qc.clear(); }
      else setUser((u) => (u ? { ...u, mfaSetupRequired: true } : u));
    });
  }, [start, qc]);

  const login = async (email: string, password: string, remember = false) => {
    const r = (await api.post<LoginResult>("/api/auth/login", { email, password, rememberMe: remember })).data;
    if (!r.mfaRequired) { setUser(r.user); await refreshMe(); }
    return r;
  };

  const logout = async () => {
    // Zorunlu doğrulama kurulumu bitmemişse sunucu sadece "tüm cihazlardan çıkış" ucuna izin verir
    await api.post(user?.mfaSetupRequired ? "/api/auth/logout-all" : "/api/auth/logout").catch(() => { /* sunucuya ulaşılamasa da ekrandan çıkılır */ });
    setUser(null);
    qc.clear();   // sonraki kişi öncekinin verisini görmesin
  };

  if (loading)
    return <Box sx={{ display: "grid", placeItems: "center", height: "100vh" }}><CircularProgress aria-label="Yükleniyor" /></Box>;

  if (unreachable)
    return (
      <Box role="alert" sx={{ display: "grid", placeContent: "center", justifyItems: "center", gap: 1.5, minHeight: "100vh", px: 3, textAlign: "center" }}>
        <Typography variant="h5" component="h1">Sunucuya şu an ulaşılamıyor</Typography>
        <Typography color="text.secondary">Oturumunuz açık. Birkaç saniye sonra yeniden deneyin.</Typography>
        <Button variant="contained" onClick={start}>Tekrar dene</Button>
      </Box>
    );

  return <Ctx.Provider value={{ user, login, setSession: setUser, refreshMe, logout }}>{children}</Ctx.Provider>;
}

export function RequireAuth({ children }: { children: ReactNode }) {
  const { user } = useAuth();
  const loc = useLocation();
  if (!user) { rememberReturn(loc.pathname + loc.search); return <Navigate to="/login" replace />; }
  // Şirket iki adımlı doğrulamayı zorunlu tuttuysa kurulum bitmeden başka ekran açılmaz
  if (user.mfaSetupRequired && loc.pathname !== "/mfa-setup") { rememberReturn(loc.pathname + loc.search); return <Navigate to="/mfa-setup" replace />; }
  return <>{children}</>;
}
