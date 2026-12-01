import { createContext, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { Navigate } from "react-router-dom";
import { Box, CircularProgress } from "@mui/material";
import { api, tokenStore, type Me } from "./api";
import { useThemeMode } from "./theme";

interface AuthCtx {
  user: Me | null;
  login: (email: string, password: string, remember?: boolean) => Promise<void>;
  setSession: (token: string, user: Me, remember?: boolean) => void;
  logout: () => void;
}

const Ctx = createContext<AuthCtx>(null!);
export const useAuth = () => useContext(Ctx);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<Me | null>(null);
  const [loading, setLoading] = useState(!!tokenStore.get());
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

  // Sayfa yenilenince token varsa kullanıcıyı geri yükle.
  useEffect(() => {
    if (!tokenStore.get()) return;
    api.get<Me>("/api/auth/me")
      .then((r) => setUser(r.data))
      .catch(() => tokenStore.clear())
      .finally(() => setLoading(false));
  }, []);

  const setSession = (token: string, u: Me, remember = true) => {
    tokenStore.set(token, remember);
    setUser(u);
  };

  const login = async (email: string, password: string, remember = false) => {
    const r = await api.post<{ token: string; user: Me }>("/api/auth/login", { email, password, rememberMe: remember });
    setSession(r.data.token, r.data.user, remember);
  };

  const logout = () => {
    tokenStore.clear();
    setUser(null);
  };

  if (loading)
    return <Box sx={{ display: "grid", placeItems: "center", height: "100vh" }}><CircularProgress /></Box>;

  return <Ctx.Provider value={{ user, login, setSession, logout }}>{children}</Ctx.Provider>;
}

export function RequireAuth({ children }: { children: ReactNode }) {
  const { user } = useAuth();
  return user ? <>{children}</> : <Navigate to="/login" replace />;
}
