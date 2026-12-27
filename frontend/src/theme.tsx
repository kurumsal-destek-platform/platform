import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { CssBaseline, ThemeProvider, alpha, createTheme, darken, getContrastRatio, lighten, useMediaQuery } from "@mui/material";

export type ThemeMode = "system" | "light" | "dark";
const KEY = "kdp_theme";
const COLOR_KEY = "kdp_theme_color";
const store = {
  get: (k: string) => { try { return localStorage.getItem(k); } catch { return null; } },
  set: (k: string, v: string) => { try { localStorage.setItem(k, v); } catch { /* tarayıcı izin vermezse sadece bu oturum */ } },
};

// Renk paleti: "çam yeşili + mercan". Sakin, sıcak bir zemin; dikkat isteyen yerlerde mercan vurgusu.
// Göz yormaması için saf beyaz/siyah yerine kâğıt tonları kullanılıyor.
export const BRAND = {
  pine: "#1d6b63", pineDark: "#134a44", pineLight: "#e3f0ed",
  coral: "#e0694a", coralLight: "#fdebe5",
  sand: "#f5f3ee", ink: "#22302e",
  sidebar: "#17302d", sidebarDark: "#0f1716",
};

// Hazır temalar (Profil > Görünüm). Herkes "esenn" ile başlar; seçim hesaba kaydedilir.
// Backend'deki Appearance.Presets listesiyle aynı adlar.
export interface ThemePreset { id: string; label: string; primary: string; secondary: string; sidebar: string; bg: string }
export const PRESETS: ThemePreset[] = [
  { id: "esenn", label: "ESENN", primary: BRAND.pine, secondary: BRAND.coral, sidebar: BRAND.sidebar, bg: BRAND.sand },
  { id: "kelebek", label: "Kelebek", primary: "#a8327f", secondary: "#7b5cd6", sidebar: "#2c1530", bg: "#f8f3f6" },
  { id: "okyanus", label: "Okyanus", primary: "#1f5fa8", secondary: "#ef8a3c", sidebar: "#12263f", bg: "#f2f5f9" },
  { id: "lavanta", label: "Lavanta", primary: "#6b5bb5", secondary: "#e0699a", sidebar: "#221d3a", bg: "#f5f3f9" },
  { id: "gunbatimi", label: "Gün batımı", primary: "#c2532e", secondary: "#2f7f8a", sidebar: "#2e1a14", bg: "#faf4ef" },
  { id: "orman", label: "Orman", primary: "#3d7a3a", secondary: "#c99a2e", sidebar: "#18291a", bg: "#f3f5ef" },
  { id: "bordo", label: "Bordo", primary: "#8e2c3e", secondary: "#c9963a", sidebar: "#2a1318", bg: "#f7f2f2" },
  { id: "grafit", label: "Grafit", primary: "#44515e", secondary: "#e0694a", sidebar: "#1b2127", bg: "#f3f4f5" },
];
export const DEFAULT_COLOR = "esenn";
const HEX = /^#[0-9a-f]{6}$/i;
export const isValidThemeColor = (c: string) => PRESETS.some((p) => p.id === c) || HEX.test(c);

// Okunabilirlik: kullanıcının seçtiği renk zemine karşı yeterli kontrast verene kadar koyulaştırılır/açılır
function readable(color: string, against: string, min: number, dark: boolean) {
  let c = color;
  for (let i = 0; i < 12 && getContrastRatio(c, against) < min; i++) c = dark ? lighten(c, 0.12) : darken(c, 0.12);
  return c;
}

// Seçilen tema rengi (hazır ad ya da "#rrggbb") → arayüzün kullandığı renkler
export function resolveColors(color: string, dark: boolean) {
  const preset = PRESETS.find((p) => p.id === color);
  const base: ThemePreset = preset ?? (HEX.test(color)
    ? { id: color, label: "Özel", primary: color, secondary: BRAND.coral, sidebar: darken(color, 0.72), bg: lighten(color, 0.955) }
    : PRESETS[0]);
  if (base.id === "esenn") {   // varsayılan tema: tasarımdaki özgün değerler birebir korunur
    return dark
      ? { primary: "#5fbfb2", secondary: "#f08a6c", sidebar: BRAND.sidebarDark, bg: "#141b1a", paper: "#1b2423" }
      : { primary: BRAND.pine, secondary: BRAND.coral, sidebar: BRAND.sidebar, bg: BRAND.sand, paper: "#fffdf9" };
  }
  if (dark) {
    const bg = darken(base.sidebar, 0.45);
    return {
      primary: readable(lighten(base.primary, 0.3), bg, 4.5, true), secondary: readable(lighten(base.secondary, 0.15), bg, 3, true),
      sidebar: darken(base.sidebar, 0.3), bg, paper: lighten(bg, 0.05),
    };
  }
  return {
    primary: readable(base.primary, "#ffffff", 4.5, false), secondary: base.secondary,
    sidebar: base.sidebar, bg: base.bg, paper: lighten(base.bg, 0.6),
  };
}

// Grafiklerde iki seri için sabit çift (renk körlüğü denetiminden geçti); tek seride tema rengi kullanılır
export const chartPair = (dark: boolean) => (dark ? ["#00a392", "#e0714f"] : ["#008a7c", "#cf5426"]);

type Patch = { themeColor?: string; themeMode?: ThemeMode };
interface ThemeCtx {
  mode: ThemeMode; resolved: "light" | "dark"; color: string; colors: ReturnType<typeof resolveColors>;
  setMode: (m: ThemeMode) => void; setColor: (c: string) => void; toggle: () => void;
  // Hesaptan gelen tercihi uygular (kaydetmeden). Giriş/çıkışta kullanılır.
  apply: (color?: string | null, mode?: string | null) => void;
  // Giriş yapılmışken her değişiklik hesaba kaydedilir; ThemeSync bağlar.
  setSaver: (fn: ((p: Patch) => void) | null) => void;
}
const Ctx = createContext<ThemeCtx>(null!);
export const useThemeMode = () => useContext(Ctx);

// Kişi avatarları için isimden sabit renk (aynı kişi hep aynı renkte görünür)
// Üzerindeki beyaz baş harfler 4,5:1 karşıtlığı geçecek koyulukta
const AVATAR = ["#1d6b63", "#b04a2e", "#326a96", "#80528f", "#8a5f0e", "#3f7440", "#a3455d", "#51608f"];
export const avatarColor = (name?: string | null) => {
  if (!name) return "#8a9592";
  let h = 0;
  for (const ch of name) h = (h * 31 + ch.charCodeAt(0)) >>> 0;
  return AVATAR[h % AVATAR.length];
};

const asMode = (m?: string | null): ThemeMode => (m === "light" || m === "dark" || m === "system" ? m : "system");

export function AppThemeProvider({ children }: { children: ReactNode }) {
  const prefersDark = useMediaQuery("(prefers-color-scheme: dark)");
  // Son kullanılan tema önbellekte: sayfa yenilenince sunucu cevabını beklemeden doğru renkle açılır
  const [mode, setModeState] = useState<ThemeMode>(() => asMode(store.get(KEY)));
  const [color, setColorState] = useState<string>(() => { const c = store.get(COLOR_KEY); return c && isValidThemeColor(c) ? c : DEFAULT_COLOR; });
  const saver = useRef<((p: Patch) => void) | null>(null);
  const resolved: "light" | "dark" = mode === "system" ? (prefersDark ? "dark" : "light") : mode;

  const apply = useCallback((c?: string | null, m?: string | null) => {
    const cc = c && isValidThemeColor(c) ? c : DEFAULT_COLOR;
    const mm = asMode(m);
    setColorState(cc); store.set(COLOR_KEY, cc);
    setModeState(mm); store.set(KEY, mm);
  }, []);
  const setMode = (m: ThemeMode) => { setModeState(m); store.set(KEY, m); saver.current?.({ themeMode: m }); };
  const setColor = (c: string) => {
    if (!isValidThemeColor(c)) return;
    setColorState(c); store.set(COLOR_KEY, c); saver.current?.({ themeColor: c });
  };
  const toggle = () => setMode(resolved === "dark" ? "light" : "dark");
  const setSaver = useCallback((fn: ((p: Patch) => void) | null) => { saver.current = fn; }, []);
  const colors = useMemo(() => resolveColors(color, resolved === "dark"), [color, resolved]);
  useEffect(() => { document.documentElement.style.colorScheme = resolved; }, [resolved]);
  useEffect(() => { document.querySelector('meta[name="theme-color"]')?.setAttribute("content", colors.sidebar); }, [colors.sidebar]);

  const theme = useMemo(() => {
    const dark = resolved === "dark";
    const t = createTheme({
      palette: dark
        ? {
            mode: "dark",
            primary: { main: colors.primary },
            secondary: { main: colors.secondary, contrastText: "#17201e" },
            success: { main: "#6cc08b" }, warning: { main: "#e8b04a" }, error: { main: "#ef7a6c" }, info: { main: "#6fa8d6" },
            background: { default: colors.bg, paper: colors.paper },
            text: { primary: "#e7ecea", secondary: "#a9b9b5" },
            divider: "rgba(255,255,255,0.08)",
          }
        : {
            mode: "light",
            primary: { main: colors.primary },
            secondary: { main: readable(colors.secondary, "#ffffff", 4.6, false), contrastText: "#fff" },
            success: { main: "#28704a", light: "#dcefe3" }, warning: { main: "#8a5a00", light: "#fbeccb" }, error: { main: "#b63a2d", light: "#fbe1dd" }, info: { main: "#2c6591", light: "#dfebf5" },
            background: { default: colors.bg, paper: colors.paper },
            text: { primary: BRAND.ink, secondary: "#55615e" },
            divider: "#e4e0d6",
            action: { hover: alpha(colors.primary, 0.06), selected: alpha(colors.primary, 0.12) },
          },
      shape: { borderRadius: 10 },
      typography: {
        fontFamily: "'Plus Jakarta Sans Variable', 'Segoe UI', Roboto, sans-serif",
        h3: { fontWeight: 800, letterSpacing: -1, lineHeight: 1.1 },
        h4: { fontWeight: 800, fontSize: "1.75rem", letterSpacing: -0.7, lineHeight: 1.2 },
        h5: { fontWeight: 800, fontSize: "1.45rem", letterSpacing: -0.5, lineHeight: 1.25 },
        h6: { fontWeight: 700, fontSize: "1.1rem", letterSpacing: -0.2 },
        subtitle1: { fontWeight: 700, lineHeight: 1.4 },
        subtitle2: { fontWeight: 700 },
        body2: { lineHeight: 1.55 },
        button: { textTransform: "none", fontWeight: 600, letterSpacing: 0 },
        caption: { lineHeight: 1.45 },
      },
    });
    const line = t.palette.divider;
    t.components = {
      MuiCssBaseline: {
        styleOverrides: {
          body: { WebkitFontSmoothing: "antialiased" },
          // Klavyeyle gezenler için her odakta aynı, belirgin çerçeve
          "a:focus-visible, button:focus-visible, [tabindex]:focus-visible, .MuiButtonBase-root:focus-visible": {
            outline: `2px solid ${t.palette.primary.main}`, outlineOffset: 2,
          },
          "@media (prefers-reduced-motion: reduce)": { "*, *::before, *::after": { animationDuration: "0.01ms !important", transitionDuration: "0.01ms !important", scrollBehavior: "auto !important" } },
          "::selection": { background: alpha(t.palette.secondary.main, 0.25) },
          "*::-webkit-scrollbar": { width: 10, height: 10 },
          "*::-webkit-scrollbar-thumb": { background: alpha(t.palette.text.primary, 0.18), borderRadius: 8, border: `2px solid ${t.palette.background.default}` },
          "*::-webkit-scrollbar-track": { background: "transparent" },
          code: { background: alpha(t.palette.primary.main, 0.1), padding: "1px 5px", borderRadius: 4, fontSize: "0.9em" },
        },
      },
      MuiPaper: { styleOverrides: { root: { backgroundImage: "none" } } },
      MuiCard: {
        defaultProps: { elevation: 0 },
        styleOverrides: { root: { border: `1px solid ${line}`, borderRadius: 12, transition: "border-color .15s, box-shadow .15s" } },
      },
      MuiButton: {
        defaultProps: { disableElevation: true },
        styleOverrides: {
          root: { borderRadius: 10, paddingInline: 16 },
          sizeSmall: { borderRadius: 8, paddingInline: 10 },
          outlined: { borderColor: line },
        },
      },
      MuiIconButton: { styleOverrides: { root: { borderRadius: 10 } } },
      MuiChip: { styleOverrides: { root: { borderRadius: 8, fontWeight: 500 }, sizeSmall: { height: 24 } } },
      MuiOutlinedInput: {
        styleOverrides: {
          root: {
            borderRadius: 10, backgroundColor: t.palette.background.paper,
            "& .MuiOutlinedInput-notchedOutline": { borderColor: line },
            "&.Mui-focused .MuiOutlinedInput-notchedOutline": { borderWidth: 2 },
          },
        },
      },
      MuiDialog: { styleOverrides: { paper: { borderRadius: 16, border: `1px solid ${line}` }, paperFullScreen: { borderRadius: 0, border: 0 } } },
      MuiSkeleton: { defaultProps: { animation: "wave" } },
      MuiToggleButton: { styleOverrides: { root: { textTransform: "none", fontWeight: 600, borderColor: line, color: t.palette.text.secondary, "&.Mui-selected": { color: t.palette.primary.main } } } },
      MuiDialogTitle: { styleOverrides: { root: { fontWeight: 700, fontSize: "1.15rem" } } },
      MuiMenu: { styleOverrides: { paper: { borderRadius: 12, border: `1px solid ${line}`, boxShadow: "0 12px 32px rgba(20,30,28,0.12)" } } },
      MuiTooltip: {
        defaultProps: { arrow: true },
        styleOverrides: { tooltip: { backgroundColor: dark ? "#e7ecea" : BRAND.ink, color: dark ? BRAND.ink : "#fff", fontSize: 12, borderRadius: 8, padding: "6px 10px" }, arrow: { color: dark ? "#e7ecea" : BRAND.ink } },
      },
      MuiTableCell: {
        styleOverrides: {
          root: { borderColor: line },
          head: { fontSize: 12.5, fontWeight: 600, color: t.palette.text.secondary, whiteSpace: "nowrap" },
        },
      },
      MuiTableRow: { styleOverrides: { root: { "&.MuiTableRow-hover:hover": { backgroundColor: t.palette.action.hover } } } },
      MuiTab: { styleOverrides: { root: { textTransform: "none", fontWeight: 600, minHeight: 44 } } },
      MuiLinearProgress: { styleOverrides: { root: { borderRadius: 4 } } },
      MuiAlert: { styleOverrides: { root: { borderRadius: 12 } } },
      MuiListSubheader: { styleOverrides: { root: { fontSize: 12, fontWeight: 600 } } },
    };
    return t;
  }, [resolved, colors]);

  return (
    <Ctx.Provider value={{ mode, resolved, color, colors, setMode, setColor, toggle, apply, setSaver }}>
      <ThemeProvider theme={theme}>
        <CssBaseline />
        {children}
      </ThemeProvider>
    </Ctx.Provider>
  );
}
