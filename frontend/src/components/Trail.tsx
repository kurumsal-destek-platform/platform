import { Box, Stack, Typography, useTheme } from "@mui/material";
import CheckIcon from "@mui/icons-material/CheckRounded";
import CloseIcon from "@mui/icons-material/CloseRounded";
import { ticketStages, type Stage } from "../tickets";
import type { Ticket } from "../api";

// ESENN'in işareti: logodaki kelebeğin sade hâli
export function Wings({ size = 16, color = "currentColor" }: { size?: number; color?: string }) {
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" fill={color} aria-hidden focusable="false">
      <path d="M11.3 11.2C10 6.6 6.4 3.4 3.4 4.3c-2.6.9-1.9 5.6 1.5 7.2 2 .9 4.6.9 6.4-.3zM11.3 12.8c-2.6.2-6 2-5.7 4.7.3 2.6 3.6 2.3 4.8 0 .7-1.4.9-3 .9-4.7z" />
      <path d="M12.7 11.2c1.3-4.6 4.9-7.8 7.9-6.9 2.6.9 1.9 5.6-1.5 7.2-2 .9-4.6.9-6.4-.3zM12.7 12.8c2.6.2 6 2 5.7 4.7-.3 2.6-3.6 2.3-4.8 0-.7-1.4-.9-3-.9-4.7z" />
    </svg>
  );
}

// Uçuş izi: logodaki noktalı iz, talebin hangi durakta olduğunu gösterir. Geçilen yol dolu, kalan yol noktalı.
export function Trail({ stages, compact }: { stages: Stage[]; compact?: boolean }) {
  const t = useTheme();
  const active = stages.find((s) => s.state === "current" || s.state === "failed") ?? stages[stages.length - 1];
  const node = compact ? 16 : 26;
  const color = (s: Stage) => s.state === "failed" ? t.palette.error.main : s.state === "todo" ? t.palette.divider : t.palette.primary.main;
  return (
    <Box>
      <Stack component="ol" direction="row" aria-label={`Aşama: ${active.label}`} sx={{ listStyle: "none", p: 0, m: 0, alignItems: "flex-start" }}>
        {stages.map((s, i) => (
          <Box component="li" key={s.label} aria-current={s.state === "current" ? "step" : undefined}
            sx={{ flex: i === 0 ? "0 0 auto" : 1, display: "flex", alignItems: "flex-start", minWidth: 0 }}>
            {i > 0 && (
              <Box sx={{ flex: 1, minWidth: 10, height: 0, mt: `${node / 2 - 1}px`, mx: 0.5,
                borderTop: s.state === "todo" ? "2px dotted" : "2px solid", borderColor: s.state === "todo" ? "text.disabled" : color(s) }} />
            )}
            <Stack sx={{ alignItems: "center", width: compact ? node : 74, flexShrink: 0, mx: compact ? 0 : -1.25 }}>
              <Box sx={{ width: node, height: node, borderRadius: "50%", display: "grid", placeItems: "center", flexShrink: 0,
                border: 2, borderColor: s.state === "todo" ? "text.disabled" : color(s),
                bgcolor: s.state === "todo" ? "transparent" : s.state === "current" ? "background.paper" : color(s),
                color: s.state === "current" ? color(s) : t.palette.getContrastText(color(s)),
                "& svg": { fontSize: compact ? 10 : 15 } }}>
                {s.state === "done" && <CheckIcon />}
                {s.state === "failed" && <CloseIcon />}
                {s.state === "current" && <Wings size={compact ? 10 : 16} />}
              </Box>
              {!compact && (
                <Typography variant="caption" sx={{ mt: 0.5, textAlign: "center", lineHeight: 1.25, fontWeight: s.state === "current" || s.state === "failed" ? 700 : 500,
                  color: s.state === "failed" ? "error.main" : s.state === "current" ? "text.primary" : "text.secondary" }}>{s.label}</Typography>
              )}
            </Stack>
          </Box>
        ))}
      </Stack>
    </Box>
  );
}

export const TicketTrail = ({ ticket, compact }: { ticket: Pick<Ticket, "status" | "assigneeId" | "approvalStatus">; compact?: boolean }) =>
  <Trail stages={ticketStages(ticket)} compact={compact} />;
