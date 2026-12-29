import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, LinearProgress, MenuItem, Stack, TextField, Tooltip, Typography,
} from "@mui/material";
import ShuffleIcon from "@mui/icons-material/AltRoute";
import { api, errorMessage, PRIORITIES, type ProjectDetail } from "../api";
import { addedPoints, loadColor, scorePercent, toApply, type DistributePreview, type TeamLoad } from "../assignment";

// "Sprinti dağıt": önizleme → yönetici değiştirir → onaylar. Önizleme kimseye atama yapmaz.
export function DistributeButton({ sprintId, project }: { sprintId: string; project: ProjectDetail }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button size="small" variant="outlined" startIcon={<ShuffleIcon />} onClick={() => setOpen(true)}>Sprinti dağıt</Button>
      {open && <DistributeDialog sprintId={sprintId} project={project} onClose={() => setOpen(false)} />}
    </>
  );
}

function DistributeDialog({ sprintId, project, onClose }: { sprintId: string; project: ProjectDetail; onClose: () => void }) {
  const qc = useQueryClient();
  const [picks, setPicks] = useState<Record<string, string>>({});
  const [error, setError] = useState("");
  const preview = useQuery({
    queryKey: ["distributePreview", sprintId],
    queryFn: async () => (await api.post<DistributePreview>(`/api/sprints/${sprintId}/distribute/preview`)).data,
    gcTime: 0,
  });
  const load = useQuery({
    queryKey: ["teamLoad", project.key],
    queryFn: async () => (await api.get<TeamLoad>(`/api/projects/${project.key}/team-load`)).data,
  });
  const apply = useMutation({
    mutationFn: () => api.post<{ assigned: number }>(`/api/sprints/${sprintId}/distribute/apply`, { assignments: toApply(preview.data!.items, picks) }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["items", project.key] });
      qc.invalidateQueries({ queryKey: ["teamLoad", project.key] });
      qc.invalidateQueries({ queryKey: ["sprintForecast", sprintId] });
      onClose();
    },
    onError: (e) => setError(errorMessage(e)),
  });

  const rows = preview.data?.items ?? [];
  const added = useMemo(() => addedPoints(rows, picks), [rows, picks]);
  const toAssign = rows.length ? toApply(rows, picks).length : 0;

  return (
    <Dialog open onClose={onClose} maxWidth="md" fullWidth>
      <DialogTitle>Sprinti dağıt</DialogTitle>
      <DialogContent>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          Atanmamış işler önce acil ve büyük olandan başlayarak dağıtıldı; her atamada kişinin yükü güncellendi. Kişiyi değiştirebilir
          ya da "Atanmasın" seçebilirsin. Onaylamadan kimseye iş verilmez.
        </Typography>
        {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
        {preview.isLoading && <LinearProgress />}
        {preview.error && <Alert severity="error">{errorMessage(preview.error)}</Alert>}
        {preview.data && rows.length === 0 && <Alert severity="success">Bu sprintte atanmamış iş yok.</Alert>}
        <Stack spacing={1.25}>
          {rows.map((r) => {
            const value = r.itemKey in picks ? picks[r.itemKey] : r.userId ?? "";
            return (
              <Stack key={r.itemKey} direction={{ xs: "column", sm: "row" }} spacing={1.5} sx={{ alignItems: { sm: "center" } }}>
                <Box sx={{ flex: 1, minWidth: 0 }}>
                  <Typography variant="body2" noWrap><b>{r.itemKey}</b> {r.title}</Typography>
                  <Typography variant="caption" color="text.secondary">
                    {PRIORITIES[r.priority as keyof typeof PRIORITIES] ?? r.priority} · {r.points ?? 3} puan
                    {r.score != null && value === r.userId && ` · puan ${scorePercent(r.score)}/100`}
                    {r.note && ` · ${r.note}`}
                  </Typography>
                  {value === r.userId && r.reasons.length > 0 && (
                    <Typography variant="caption" color="text.secondary" sx={{ display: "block" }} noWrap>{r.reasons.join(" · ")}</Typography>
                  )}
                </Box>
                <TextField select size="small" value={value} sx={{ width: { sm: 220 } }}
                  onChange={(e) => setPicks((p) => ({ ...p, [r.itemKey]: e.target.value }))}>
                  <MenuItem value="">Atanmasın</MenuItem>
                  {project.members.map((m) => (
                    <MenuItem key={m.userId} value={m.userId}>
                      {m.fullName}{m.userId === r.userId ? " (önerilen)" : r.alternatives.some((a) => a.userId === m.userId) ? " (alternatif)" : ""}
                    </MenuItem>
                  ))}
                </TextField>
              </Stack>
            );
          })}
        </Stack>
        {rows.length > 0 && load.data && (
          <Box sx={{ mt: 3 }}>
            <Typography variant="subtitle2" sx={{ mb: 1 }}>Dağıtımdan sonra yük</Typography>
            <Stack spacing={0.75}>
              {load.data.members.map((m) => {
                const after = m.openPoints + (added[m.userId] ?? 0);
                const pct = Math.round((100 * after) / Math.max(1, m.capacity));
                return (
                  <Stack key={m.userId} direction="row" spacing={1} sx={{ alignItems: "center" }}>
                    <Typography variant="body2" sx={{ width: 160 }} noWrap>{m.name}</Typography>
                    <Tooltip title={`${m.openPoints} mevcut + ${added[m.userId] ?? 0} yeni / ${m.capacity} kapasite`}>
                      <LinearProgress variant="determinate" value={Math.min(100, pct)} color={loadColor(pct)} sx={{ flex: 1, height: 6, borderRadius: 3 }} />
                    </Tooltip>
                    <Typography variant="caption" sx={{ width: 90, textAlign: "right" }}>{after}/{m.capacity}</Typography>
                    {pct > 100 && <Chip size="small" color="error" label="Kapasite aşılıyor" />}
                  </Stack>
                );
              })}
            </Stack>
          </Box>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Vazgeç</Button>
        <Button variant="contained" disabled={!toAssign || apply.isPending} onClick={() => apply.mutate()}>
          {toAssign ? `${toAssign} işi ata` : "Atanacak iş yok"}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
