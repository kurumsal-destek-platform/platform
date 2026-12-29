import { useQuery } from "@tanstack/react-query";
import { Box, Card, Chip, LinearProgress, Stack, Tooltip, Typography } from "@mui/material";
import CasinoIcon from "@mui/icons-material/CasinoOutlined";
import { api, type ProjectDetail } from "../api";
import { fmtDay, forecastTone, type SprintForecast as ForecastT } from "../assignment";
import { DistributeButton } from "./DistributeDialog";

// Sprint kartı: Monte Carlo bitirme olasılığı ("%72 olasılıkla zamanında biter") + yöneticiye "Sprinti dağıt"
export default function SprintForecast({ sprintId, project, isManager }: { sprintId: string; project: ProjectDetail; isManager: boolean }) {
  const q = useQuery({
    queryKey: ["sprintForecast", sprintId],
    queryFn: async () => (await api.get<ForecastT>(`/api/sprints/${sprintId}/forecast`)).data,
  });
  const f = q.data;
  if (!f && !isManager) return null;
  const tone = forecastTone(f?.probability);
  const pct = f?.probability != null ? Math.round(f.probability * 100) : null;

  return (
    <Card sx={{ mb: 2, p: 1.5 }}>
      <Stack direction={{ xs: "column", sm: "row" }} spacing={2} sx={{ alignItems: { sm: "center" } }}>
        <CasinoIcon color={f?.available ? tone : "disabled"} />
        <Box sx={{ flex: 1, minWidth: 0 }}>
          {f?.available && pct != null ? (
            <>
              <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap" }}>
                <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>%{pct} olasılıkla zamanında biter</Typography>
                {f.label && <Chip size="small" color={tone} label={f.label} />}
              </Stack>
              <LinearProgress variant="determinate" value={pct} color={tone} sx={{ my: 0.75, height: 6, borderRadius: 3, maxWidth: 360 }} />
              <Tooltip title={f.method ?? ""}>
                <Typography variant="caption" color="text.secondary">
                  Kalan {f.remainingPoints} puan · {f.daysLeft} gün · ekip günde ort. {f.meanPointsPerDay} puan bitiriyor
                  {f.p50Date && ` · büyük olasılıkla ${fmtDay(f.p50Date)}`}{f.p85Date && `, en geç ~${fmtDay(f.p85Date)}`}
                  {` · ${(f.simulations ?? 0).toLocaleString("tr-TR")} senaryo`}
                </Typography>
              </Tooltip>
            </>
          ) : (
            <Typography variant="body2" color="text.secondary">{f?.message ?? "Bitirme olasılığı hesaplanıyor…"}</Typography>
          )}
        </Box>
        {isManager && <DistributeButton sprintId={sprintId} project={project} />}
      </Stack>
    </Card>
  );
}
