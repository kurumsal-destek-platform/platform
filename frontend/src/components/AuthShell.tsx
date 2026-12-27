import { useState, type ReactNode } from "react";
import { Box, IconButton, InputAdornment, LinearProgress, Stack, TextField, Typography } from "@mui/material";
import Visibility from "@mui/icons-material/VisibilityOutlined";
import VisibilityOff from "@mui/icons-material/VisibilityOffOutlined";
import CheckIcon from "@mui/icons-material/CheckCircle";
import DotIcon from "@mui/icons-material/RadioButtonUnchecked";
import { BRAND } from "../theme";
import { PASSWORD_RULES } from "../api";

// Uçuş izi: logodaki noktalı iz burada talebin yolculuğunu anlatır
const STOPS = [
  { x: 58, y: 330, title: "Yazarsınız", body: "Türü seçin, formu doldurun." },
  { x: 196, y: 214, title: "Onaylanır", body: "Yöneticiniz telefondan karar verir." },
  { x: 332, y: 96, title: "Çözülür", body: "Her adımda haberiniz olur." },
];
function FlightPath() {
  return (
    <Box sx={{ position: "relative", width: "100%", maxWidth: 520, aspectRatio: "520 / 420" }}>
      <Box component="svg" viewBox="0 0 520 420" aria-hidden sx={{ position: "absolute", inset: 0, width: "100%", height: "100%", overflow: "visible" }}>
        <path d="M-60 410 C 0 400 20 350 58 330 S 150 290 150 250 S 170 224 196 214 S 300 200 300 150 S 310 108 332 96 S 400 70 432 34" fill="none"
          stroke="#f0b25a" strokeWidth="4" strokeLinecap="round" strokeDasharray="0.1 13" />
        {STOPS.map((s) => <circle key={s.title} cx={s.x} cy={s.y} r="9" fill={BRAND.sidebar} stroke="#fff" strokeWidth="3" />)}
      </Box>
      <Box component="img" src="/esenn-logo.svg" alt="" sx={{ position: "absolute", width: "23%", left: "80%", top: "-14%", transform: "rotate(18deg)" }} />
      <Box component="ul" sx={{ m: 0, p: 0 }}>{STOPS.map((s) => (
        <Box key={s.title} component="li" sx={{ position: "absolute", left: `${((s.x + 24) / 520) * 100}%`, top: `${((s.y - 6) / 420) * 100}%`, width: 190, listStyle: "none" }}>
          <Typography sx={{ fontWeight: 800, fontSize: 19, lineHeight: 1.1, color: "#fff" }}>{s.title}</Typography>
          <Typography variant="body2" sx={{ color: "rgba(236,244,241,0.8)" }}>{s.body}</Typography>
        </Box>
      ))}</Box>
    </Box>
  );
}

// Giriş, kayıt, doğrulama ekranlarının ortak düzeni
export function AuthShell({ title, subtitle, children, wide }: { title: string; subtitle?: string; children: ReactNode; wide?: boolean }) {
  return (
    <Box sx={{ minHeight: "100vh", display: "grid", gridTemplateColumns: { xs: "1fr", md: "minmax(420px, 47%) 1fr" }, bgcolor: "background.default" }}>
      <Box component="aside" aria-label="ESENN hakkında" sx={{ display: { xs: "none", md: "flex" }, flexDirection: "column", justifyContent: "space-between", gap: 4, p: { md: 5, lg: 7 }, bgcolor: BRAND.sidebar, color: "#ecf4f1", overflow: "hidden" }}>
        <Box>
          <Typography sx={{ fontWeight: 800, fontSize: 22, letterSpacing: 1.5 }}>ESENN</Typography>
          <Typography component="p" sx={{ fontSize: { md: 34, lg: 42 }, fontWeight: 800, lineHeight: 1.1, letterSpacing: -1.2, mt: { md: 3, lg: 5 }, maxWidth: 480, textWrap: "balance" }}>
            Talebiniz nerede, artık hep belli.
          </Typography>
        </Box>
        <FlightPath />
        <Typography variant="body2" sx={{ color: "rgba(236,244,241,0.72)" }}>Kurumsal destek, onay ve bilgi bankası platformu</Typography>
      </Box>
      <Box component="main" sx={{ display: "grid", placeItems: { xs: "start center", sm: "center" }, px: 2.5, py: { xs: 5, sm: 4 } }}>
        <Box sx={{ width: "100%", maxWidth: wide ? 560 : 400 }}>
          <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 4, display: { md: "none" } }}>
            <Box component="img" src="/esenn-logo.svg" alt="" width={40} height={40} />
            <Typography sx={{ fontWeight: 800, fontSize: 21, letterSpacing: 1.5, color: "primary.main" }}>ESENN</Typography>
          </Stack>
          <Typography variant="h4" component="h1" sx={{ mb: subtitle ? 0.75 : 3 }}>{title}</Typography>
          {subtitle && <Typography color="text.secondary" sx={{ mb: 3 }}>{subtitle}</Typography>}
          {children}
        </Box>
      </Box>
    </Box>
  );
}

export function PasswordField(props: { label: string; value: string; onChange: (v: string) => void; autoComplete?: string; autoFocus?: boolean }) {
  const [show, setShow] = useState(false);
  return (
    <TextField label={props.label} type={show ? "text" : "password"} value={props.value} fullWidth required
      autoComplete={props.autoComplete} autoFocus={props.autoFocus}
      onChange={(e) => props.onChange(e.target.value)}
      slotProps={{
        input: {
          endAdornment: (
            <InputAdornment position="end">
              <IconButton size="small" onClick={() => setShow((s) => !s)} aria-label={show ? "Şifreyi gizle" : "Şifreyi göster"}>
                {show ? <VisibilityOff fontSize="small" /> : <Visibility fontSize="small" />}
              </IconButton>
            </InputAdornment>
          ),
        },
      }} />
  );
}

// Şifre gücü göstergesi + kural listesi
export function PasswordStrength({ password }: { password: string }) {
  const passed = PASSWORD_RULES.filter((r) => r.test(password)).length + (password.length >= 12 ? 1 : 0);
  const pct = (passed / (PASSWORD_RULES.length + 1)) * 100;
  const color = pct < 50 ? "error" : pct < 100 ? "warning" : "success";
  const label = !password ? "" : pct < 50 ? "Zayıf" : pct < 80 ? "Orta" : pct < 100 ? "İyi" : "Güçlü";
  return (
    <Box>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
        <LinearProgress variant="determinate" aria-label="Şifre gücü" value={password ? pct : 0} color={color} sx={{ flex: 1, height: 6, borderRadius: 3 }} />
        <Typography variant="caption" sx={{ width: 44 }}>{label}</Typography>
      </Stack>
      <Stack direction="row" sx={{ flexWrap: "wrap", gap: 1.5, mt: 1 }}>
        {PASSWORD_RULES.map((r) => {
          const ok = r.test(password);
          return (
            <Stack key={r.label} direction="row" spacing={0.5} sx={{ alignItems: "center", color: ok ? "success.main" : "text.secondary" }}>
              {ok ? <CheckIcon sx={{ fontSize: 14 }} /> : <DotIcon sx={{ fontSize: 14 }} />}
              <Typography variant="caption">{r.label}</Typography>
            </Stack>
          );
        })}
      </Stack>
    </Box>
  );
}
