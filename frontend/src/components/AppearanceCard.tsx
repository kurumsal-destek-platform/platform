import { useRef, type ReactNode } from "react";
import { Box, Button, ButtonBase, Card, CardContent, Stack, ToggleButton, ToggleButtonGroup, Tooltip, Typography } from "@mui/material";
import CheckIcon from "@mui/icons-material/CheckRounded";
import ColorizeIcon from "@mui/icons-material/ColorizeOutlined";
import LightIcon from "@mui/icons-material/LightModeOutlined";
import DarkIcon from "@mui/icons-material/DarkModeOutlined";
import AutoIcon from "@mui/icons-material/BrightnessAutoOutlined";
import { DEFAULT_COLOR, PRESETS, resolveColors, useThemeMode, type ThemeMode } from "../theme";

// Tek bir renk kartı: yan menü rengi + ana renk + vurgu rengi küçük bir pencere gibi gösterilir
function Swatch({ label, color, selected, onClick, children }: { label: string; color: string; selected: boolean; onClick: () => void; children?: ReactNode }) {
  const { resolved } = useThemeMode();
  const c = resolveColors(color, resolved === "dark");
  return (
    <ButtonBase onClick={onClick} aria-pressed={selected} aria-label={`${label} teması`}
      sx={{ flexDirection: "column", gap: 0.75, p: 0.75, borderRadius: 3, border: 2, borderColor: selected ? "primary.main" : "transparent",
        "&:hover": { bgcolor: "action.hover" }, "&:focus-visible": { outline: 2, outlineColor: "primary.main" } }}>
      <Box sx={{ width: 76, height: 52, borderRadius: 2, overflow: "hidden", display: "flex", position: "relative",
        boxShadow: "inset 0 0 0 1px rgba(0,0,0,0.08)", bgcolor: c.bg }}>
        <Box sx={{ width: 20, bgcolor: c.sidebar }} />
        <Box sx={{ flex: 1, p: 0.75, display: "flex", flexDirection: "column", gap: 0.5 }}>
          <Box sx={{ height: 7, width: "70%", borderRadius: 1, bgcolor: c.primary }} />
          <Box sx={{ height: 5, width: "90%", borderRadius: 1, bgcolor: c.paper }} />
          <Box sx={{ height: 9, width: 22, borderRadius: 1, bgcolor: c.secondary, mt: "auto" }} />
        </Box>
        {selected && (
          <Box sx={{ position: "absolute", top: 4, right: 4, width: 18, height: 18, borderRadius: "50%", bgcolor: "primary.main",
            color: "primary.contrastText", display: "grid", placeItems: "center" }}><CheckIcon sx={{ fontSize: 14 }} /></Box>
        )}
        {children}
      </Box>
      <Typography variant="caption" sx={{ fontWeight: selected ? 700 : 500 }}>{label}</Typography>
    </ButtonBase>
  );
}

// Profil > Görünüm: Edge'deki gibi hazır renkler + özel renk + açık/koyu. Seçim anında uygulanır ve hesaba kaydedilir.
export default function AppearanceCard() {
  const { color, mode, setColor, setMode } = useThemeMode();
  const picker = useRef<HTMLInputElement>(null);
  const custom = color.startsWith("#");

  return (
    <Card variant="outlined" sx={{ mb: 2 }}>
      <CardContent>
        <Stack direction="row" sx={{ alignItems: "center", mb: 0.5 }}>
          <Typography variant="subtitle1" sx={{ fontWeight: 600, flex: 1 }}>Görünüm</Typography>
          {color !== DEFAULT_COLOR && <Button size="small" onClick={() => setColor(DEFAULT_COLOR)}>Varsayılana dön</Button>}
        </Stack>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          Seçiminiz hesabınıza kaydedilir; hangi bilgisayardan girerseniz girin aynı temayı görürsünüz. Ekip arkadaşlarınızın görünümü değişmez.
        </Typography>

        <Typography variant="body2" sx={{ fontWeight: 600, mb: 1 }}>Mod</Typography>
        <ToggleButtonGroup exclusive size="small" value={mode} onChange={(_, v: ThemeMode | null) => v && setMode(v)} sx={{ mb: 2.5 }}>
          <ToggleButton value="light"><LightIcon fontSize="small" sx={{ mr: 0.75 }} />Açık</ToggleButton>
          <ToggleButton value="dark"><DarkIcon fontSize="small" sx={{ mr: 0.75 }} />Koyu</ToggleButton>
          <ToggleButton value="system"><AutoIcon fontSize="small" sx={{ mr: 0.75 }} />Sistemle aynı</ToggleButton>
        </ToggleButtonGroup>

        <Typography variant="body2" sx={{ fontWeight: 600, mb: 1 }}>Tema rengi</Typography>
        <Box sx={{ display: "flex", flexWrap: "wrap", gap: 0.5 }}>
          {PRESETS.map((p) => <Swatch key={p.id} label={p.label} color={p.id} selected={color === p.id} onClick={() => setColor(p.id)} />)}
          <Tooltip title="Kendi renginizi seçin">
            <span>
              <Swatch label="Özel renk" color={custom ? color : DEFAULT_COLOR} selected={custom} onClick={() => picker.current?.click()}>
                {!custom && (
                  <Box sx={{ position: "absolute", inset: 0, display: "grid", placeItems: "center", bgcolor: "rgba(255,255,255,0.72)" }}>
                    <ColorizeIcon fontSize="small" sx={{ color: "#22302e" }} />
                  </Box>
                )}
              </Swatch>
            </span>
          </Tooltip>
          {/* Tarayıcının kendi renk seçicisi; sürüklerken anında önizlenir, bırakınca kaydedilir */}
          <input ref={picker} type="color" value={custom ? color : "#1d6b63"} onChange={(e) => setColor(e.target.value)}
            style={{ position: "absolute", opacity: 0, width: 0, height: 0, pointerEvents: "none" }} aria-hidden tabIndex={-1} />
        </Box>
        {custom && (
          <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: 1 }}>
            Özel renk: {color.toUpperCase()}. Okunabilirlik için yazı ve düğmelerde tonu otomatik ayarlanır.
          </Typography>
        )}
      </CardContent>
    </Card>
  );
}
