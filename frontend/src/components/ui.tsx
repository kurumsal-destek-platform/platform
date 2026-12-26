import type { ReactNode } from "react";
import { Alert, AlertTitle, Box, Button, Card, CardContent, IconButton, Skeleton, Stack, Tooltip, Typography, type SxProps, type Theme } from "@mui/material";
import CopyIcon from "@mui/icons-material/ContentCopyOutlined";
import { errorMessage, errorTrace } from "../api";

// Sayfa başlığı: her ekranda aynı yerde başlık, kısa açıklama ve ana işlemler
export function PageHeader({ title, description, actions, children }: { title: ReactNode; description?: ReactNode; actions?: ReactNode; children?: ReactNode }) {
  return (
    <Box component="header" sx={{ mb: 3 }}>
      <Stack direction="row" sx={{ alignItems: "flex-start", gap: 2, flexWrap: "wrap" }}>
        <Box sx={{ flex: "1 1 280px", minWidth: 0 }}>
          <Typography variant="h5" component="h1">{title}</Typography>
          {description && <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5, maxWidth: "68ch" }}>{description}</Typography>}
        </Box>
        {actions && <Stack direction="row" sx={{ gap: 1, flexWrap: "wrap", alignItems: "center" }}>{actions}</Stack>}
      </Stack>
      {children}
    </Box>
  );
}

// Başlıklı kart
export function Section({ title, hint, action, icon, children, sx, dense }: {
  title: ReactNode; hint?: ReactNode; action?: ReactNode; icon?: ReactNode; children?: ReactNode; sx?: SxProps<Theme>; dense?: boolean;
}) {
  return (
    <Card component="section" sx={sx}>
      <CardContent sx={{ p: { xs: 2, sm: 2.5 }, "&:last-child": { pb: { xs: 2, sm: 2.5 } } }}>
        <Stack direction="row" spacing={1.25} sx={{ alignItems: hint ? "flex-start" : "center", mb: children ? (dense ? 1 : 2) : 0 }}>
          {icon && <Box sx={{ display: "flex", color: "primary.main", mt: hint ? 0.25 : 0 }}>{icon}</Box>}
          <Box sx={{ flex: 1, minWidth: 0 }}>
            <Typography variant="subtitle1" component="h2">{title}</Typography>
            {hint && <Typography variant="body2" color="text.secondary" sx={{ maxWidth: "70ch" }}>{hint}</Typography>}
          </Box>
          {action}
        </Stack>
        {children}
      </CardContent>
    </Card>
  );
}

// Boş durum: ne olduğunu ve sıradaki adımı söyler
export function EmptyState({ title, body, action, icon, compact }: { title: string; body?: ReactNode; action?: ReactNode; icon?: ReactNode; compact?: boolean }) {
  return (
    <Box sx={{ py: compact ? 3 : 6, px: 2, textAlign: "center", maxWidth: 440, mx: "auto" }}>
      {icon && <Box sx={{ color: "primary.main", mb: 1, "& svg": { fontSize: compact ? 28 : 36 } }}>{icon}</Box>}
      <Typography sx={{ fontWeight: 700 }}>{title}</Typography>
      {body && <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>{body}</Typography>}
      {action && <Box sx={{ mt: 2 }}>{action}</Box>}
    </Box>
  );
}

// Veri yüklenemedi: ne olduğu, tekrar deneme ve (varsa) destek numarası
export function ErrorState({ error, onRetry, sx }: { error: unknown; onRetry?: () => void; sx?: SxProps<Theme> }) {
  if (!error) return null;
  const trace = errorTrace(error);
  return (
    <Alert severity="error" sx={sx} action={onRetry && <Button color="inherit" size="small" onClick={onRetry}>Tekrar dene</Button>}>
      {trace && <AlertTitle>Beklenmeyen bir hata oluştu</AlertTitle>}
      {errorMessage(error)}
      {trace && <SupportNumber trace={trace} />}
    </Alert>
  );
}

export function SupportNumber({ trace }: { trace: string }) {
  return (
    <Stack direction="row" spacing={0.5} sx={{ alignItems: "center", mt: 0.5 }}>
      <Typography variant="body2">Destek numarası: <code>{trace}</code></Typography>
      <CopyButton text={trace} label="Destek numarasını kopyala" />
    </Stack>
  );
}

export function CopyButton({ text, label }: { text: string; label: string }) {
  return (
    <Tooltip title={label}>
      <IconButton size="small" color="inherit" aria-label={label} onClick={() => copyText(text)}><CopyIcon sx={{ fontSize: 16 }} /></IconButton>
    </Tooltip>
  );
}

// Pano API'si sadece HTTPS/localhost'ta var; şirket içi http adresinde eski yönteme düşülür
export async function copyText(text: string): Promise<boolean> {
  try { await navigator.clipboard.writeText(text); return true; } catch { /* aşağıda dene */ }
  const el = document.createElement("textarea");
  el.value = text; el.style.position = "fixed"; el.style.opacity = "0";
  (document.querySelector("[role=dialog]") ?? document.body).appendChild(el);
  el.select();
  try { return document.execCommand("copy"); } catch { return false; } finally { el.remove(); }
}

export function ListSkeleton({ rows = 6, height = 52 }: { rows?: number; height?: number }) {
  return (
    <Stack spacing={1} role="status" aria-label="Yükleniyor">
      {Array.from({ length: rows }, (_, i) => <Skeleton key={i} variant="rounded" height={height} sx={{ opacity: 1 - i / (rows * 1.4) }} />)}
    </Stack>
  );
}

export function PageSkeleton() {
  return (
    <Box role="status" aria-label="Sayfa yükleniyor">
      <Skeleton variant="text" width={220} height={38} />
      <Skeleton variant="text" width="min(420px, 90%)" sx={{ mb: 3 }} />
      <Box sx={{ display: "grid", gap: 2, gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(4, 1fr)" }, mb: 2 }}>
        {[0, 1, 2, 3].map((i) => <Skeleton key={i} variant="rounded" height={92} />)}
      </Box>
      <ListSkeleton rows={5} />
    </Box>
  );
}

export const Kbd = ({ children }: { children: ReactNode }) => (
  <Box component="kbd" sx={{ fontFamily: "inherit", fontSize: 11, fontWeight: 600, lineHeight: 1.6, border: 1, borderColor: "divider", borderBottomWidth: 2, borderRadius: 1, px: 0.75, color: "text.secondary" }}>{children}</Box>
);

// Yatay kaydırılabilen tablo alanı: klavyeyle de kaydırılabilsin
export function ScrollArea({ label, children, sx }: { label: string; children: ReactNode; sx?: SxProps<Theme> }) {
  return <Box role="region" aria-label={label} tabIndex={0} sx={{ overflowX: "auto", ...sx as object }}>{children}</Box>;
}
