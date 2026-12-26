import { useEffect, useRef, type ClipboardEvent, type KeyboardEvent } from "react";
import { Box, Typography } from "@mui/material";
import { CODE_LENGTH, isComplete, placeDigits, removeDigit } from "../mfa";

// Altı kutulu doğrulama kodu: yapıştırma, telefonun SMS/uygulama önerisi, ok tuşları ve otomatik gönderim
export default function CodeInput({ value, onChange, onComplete, disabled, error, label = "Doğrulama kodu", autoFocus = true }: {
  value: string; onChange: (v: string) => void; onComplete?: (code: string) => void; disabled?: boolean; error?: boolean; label?: string; autoFocus?: boolean;
}) {
  const refs = useRef<(HTMLInputElement | null)[]>([]);
  const focus = (i: number) => { const el = refs.current[i]; el?.focus(); el?.select(); };
  useEffect(() => { if (autoFocus) focus(0); }, []);   // eslint-disable-line react-hooks/exhaustive-deps
  // Hatalı kod temizlenince baştan yazmak için ilk kutuya dön
  useEffect(() => { if (error && !value && !disabled) focus(0); }, [error, value, disabled]);

  const apply = (r: { code: string; focus: number }) => {
    onChange(r.code);
    focus(r.focus);
    if (isComplete(r.code) && r.code !== value) onComplete?.(r.code);
  };
  const onKey = (i: number) => (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === "Backspace" || e.key === "Delete") { e.preventDefault(); apply(removeDigit(value, i)); }
    else if (e.key === "ArrowLeft") { e.preventDefault(); focus(Math.max(0, i - 1)); }
    else if (e.key === "ArrowRight") { e.preventDefault(); focus(Math.min(CODE_LENGTH - 1, i + 1)); }
    else if (e.key === "Home") { e.preventDefault(); focus(0); }
    else if (e.key === "End") { e.preventDefault(); focus(CODE_LENGTH - 1); }
  };
  const onPaste = (e: ClipboardEvent<HTMLInputElement>) => { e.preventDefault(); apply(placeDigits("", 0, e.clipboardData.getData("text"))); };

  return (
    <Box role="group" aria-label={label}>
      <Typography variant="body2" sx={{ fontWeight: 600, mb: 1 }} aria-hidden>{label}</Typography>
      <Box sx={{ display: "grid", gridTemplateColumns: "repeat(6, 1fr)", gap: { xs: 0.75, sm: 1 }, maxWidth: 360 }}>
        {Array.from({ length: CODE_LENGTH }, (_, i) => (
          <Box key={i} component="input" ref={(el: HTMLInputElement | null) => { refs.current[i] = el; }}
            type="text" inputMode="numeric" autoComplete={i === 0 ? "one-time-code" : "off"} maxLength={CODE_LENGTH}
            aria-label={`${i + 1}. rakam`} aria-invalid={error || undefined} disabled={disabled} value={value[i] ?? ""}
            onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
              const raw = e.target.value;
              // kutuda zaten rakam varsa yeni yazılan geçerli olsun
              apply(placeDigits(value, i, raw.length === 2 && value[i] ? raw.replace(value[i], "") || value[i] : raw));
            }}
            onKeyDown={onKey(i)} onPaste={onPaste} onFocus={(e: React.FocusEvent<HTMLInputElement>) => e.target.select()}
            sx={{
              width: "100%", height: 56, textAlign: "center", font: "inherit", fontSize: 24, fontWeight: 700, color: "text.primary", bgcolor: "background.paper",
              border: 2, borderColor: error ? "error.main" : value[i] ? "primary.main" : "divider", borderRadius: 2, boxSizing: "border-box", caretColor: "transparent",
              ml: 0, "&:focus": { outline: 2, outlineColor: "primary.main", outlineOffset: 1 }, "&:disabled": { opacity: 0.6 },
            }} />
        ))}
      </Box>
    </Box>
  );
}
