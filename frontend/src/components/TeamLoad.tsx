import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Autocomplete, Box, Button, Card, Chip, Dialog, DialogActions, DialogContent, DialogTitle, IconButton, LinearProgress,
  MenuItem, Stack, TextField, Tooltip, Typography,
} from "@mui/material";
import EditIcon from "@mui/icons-material/EditOutlined";
import DeleteIcon from "@mui/icons-material/DeleteOutlined";
import BeachIcon from "@mui/icons-material/BeachAccessOutlined";
import { api, errorMessage } from "../api";
import {
  fmtDay, loadColor, MODES, todayIso, type Absence, type AssignmentMode, type AssignmentStats, type TeamLoad as TeamLoadT, type TeamMember,
} from "../assignment";
import { Person } from "./common";

// Proje > Üyeler: ekip yükü, kapasite/izin ve atama modu
export default function TeamLoad({ projectKey, isManager, myId }: { projectKey: string; isManager: boolean; myId: string }) {
  const qc = useQueryClient();
  const [edit, setEdit] = useState<TeamMember | null>(null);
  const [error, setError] = useState("");
  const q = useQuery({
    queryKey: ["teamLoad", projectKey],
    queryFn: async () => (await api.get<TeamLoadT>(`/api/projects/${projectKey}/team-load`)).data,
  });
  const stats = useQuery({
    queryKey: ["assignmentStats", projectKey],
    queryFn: async () => (await api.get<AssignmentStats>(`/api/projects/${projectKey}/assignment-stats`)).data,
    enabled: isManager,
  });
  const mode = useMutation({
    mutationFn: (m: AssignmentMode) => api.put(`/api/projects/${projectKey}/assignment-mode`, { mode: m }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["teamLoad", projectKey] }),
    onError: (e) => setError(errorMessage(e)),
  });

  if (q.error) return <Alert severity="error">{errorMessage(q.error)}</Alert>;
  const d = q.data;
  const current = MODES.find((m) => m.key === d?.assignmentMode) ?? MODES[1];

  return (
    <Stack spacing={2}>
      {error && <Alert severity="error" onClose={() => setError("")}>{error}</Alert>}
      <Card sx={{ p: 2 }}>
        <Stack direction={{ xs: "column", sm: "row" }} spacing={2} sx={{ alignItems: { sm: "center" } }}>
          <Box sx={{ flex: 1 }}>
            <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>Akıllı atama</Typography>
            <Typography variant="body2" color="text.secondary">{current.help}</Typography>
          </Box>
          <TextField select size="small" label="Mod" value={d?.assignmentMode ?? "suggest"} disabled={!isManager || mode.isPending}
            onChange={(e) => mode.mutate(e.target.value as AssignmentMode)} sx={{ minWidth: 170 }}>
            {MODES.map((m) => <MenuItem key={m.key} value={m.key}>{m.label}</MenuItem>)}
          </TextField>
        </Stack>
        {isManager && stats.data && stats.data.total > 0 && (
          <Stack direction="row" spacing={1} sx={{ mt: 1.5, flexWrap: "wrap", rowGap: 1 }}>
            {stats.data.acceptanceRate != null && <Chip size="small" label={`Öneri kabul oranı %${Math.round(stats.data.acceptanceRate * 100)}`} />}
            {stats.data.autoKeptRate != null && <Chip size="small" label={`Otomatik atamalar korunma %${Math.round(stats.data.autoKeptRate * 100)}`} />}
            <Chip size="small" variant="outlined" label={`${stats.data.total} karar · ${stats.data.undone} geri alındı`} />
          </Stack>
        )}
      </Card>

      <Card sx={{ p: 2 }}>
        <Typography variant="subtitle1" sx={{ fontWeight: 700, mb: 1 }}>Ekip yükü</Typography>
        <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 1.5 }}>
          Kapasite: haftalık puan × {d?.sprintWeeks ?? 2} hafta. Kapasitesi dolan ya da izinli kişiye sistem iş önermez.
        </Typography>
        {q.isLoading && <LinearProgress />}
        <Stack spacing={1.5}>
          {d?.members.map((m) => (
            <Stack key={m.userId} direction={{ xs: "column", md: "row" }} spacing={1.5} sx={{ alignItems: { md: "center" } }}>
              <Box sx={{ width: { md: 220 } }}>
                <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                  <Person name={m.name} />
                  {m.onLeave && <Chip size="small" color="warning" icon={<BeachIcon />} label="İzinde" />}
                </Stack>
              </Box>
              <Box sx={{ flex: 1 }}>
                <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                  <LinearProgress variant="determinate" value={Math.min(100, m.loadPercent)} color={loadColor(m.loadPercent)}
                    sx={{ flex: 1, height: 8, borderRadius: 4 }} />
                  <Typography variant="body2" sx={{ width: 120, textAlign: "right" }}>{m.openPoints}/{m.capacity} puan · %{m.loadPercent}</Typography>
                </Stack>
                <Stack direction="row" spacing={0.5} sx={{ mt: 0.5, flexWrap: "wrap", rowGap: 0.5 }}>
                  {m.pointsPerWeek > 0 && <Chip size="small" variant="outlined" label={`Hız ~${m.pointsPerWeek}/hafta`} />}
                  {m.expertise.slice(0, 5).map((e) => <Chip key={e} size="small" label={e} />)}
                  {m.absences.map((a) => <Chip key={a.id} size="small" variant="outlined" icon={<BeachIcon />} label={`${fmtDay(a.from)}–${fmtDay(a.to)}`} />)}
                </Stack>
              </Box>
              {(isManager || m.userId === myId) && (
                <Tooltip title="Kapasite, uzmanlık ve izin">
                  <IconButton size="small" onClick={() => setEdit(m)}><EditIcon fontSize="small" /></IconButton>
                </Tooltip>
              )}
            </Stack>
          ))}
        </Stack>
      </Card>
      {edit && <CapacityDialog member={edit} onClose={() => { setEdit(null); qc.invalidateQueries({ queryKey: ["teamLoad", projectKey] }); }} />}
    </Stack>
  );
}

// Kişinin haftalık kapasitesi, uzmanlıkları ve izinleri (Profil sayfasında da kullanılır)
export function CapacityDialog({ member, onClose }: {
  member: { userId: string; name: string; weeklyCapacity: number; expertise: string[] }; onClose: () => void;
}) {
  const qc = useQueryClient();
  const [cap, setCap] = useState(String(member.weeklyCapacity));
  const [exp, setExp] = useState<string[]>(member.expertise);
  const [from, setFrom] = useState(todayIso());
  const [to, setTo] = useState(todayIso());
  const [reason, setReason] = useState("İzin");
  const [error, setError] = useState("");
  const absences = useQuery({
    queryKey: ["absences", member.userId],
    queryFn: async () => (await api.get<Absence[]>(`/api/users/${member.userId}/absences`)).data,
  });
  const save = useMutation({
    mutationFn: () => api.put(`/api/users/${member.userId}/capacity`, { weeklyCapacityPoints: Number(cap), expertise: exp }),
    onSuccess: onClose, onError: (e) => setError(errorMessage(e)),
  });
  const add = useMutation({
    mutationFn: () => api.post(`/api/users/${member.userId}/absences`, { from, to, reason }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["absences", member.userId] }), onError: (e) => setError(errorMessage(e)),
  });
  const del = useMutation({
    mutationFn: (id: string) => api.delete(`/api/users/${member.userId}/absences/${id}`),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["absences", member.userId] }),
  });
  const capNum = Number(cap);
  const capOk = Number.isInteger(capNum) && capNum >= 0 && capNum <= 100;

  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>{member.name}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {error && <Alert severity="error" onClose={() => setError("")}>{error}</Alert>}
          <TextField label="Haftalık kapasite (puan)" type="number" value={cap} onChange={(e) => setCap(e.target.value)}
            error={!capOk} helperText={capOk ? `Sprint kapasitesi: ${capNum * 2} puan` : "0–100 arası tam sayı"}
            slotProps={{ htmlInput: { min: 0, max: 100 } }} />
          <Autocomplete multiple freeSolo options={[] as string[]} value={exp} onChange={(_, v) => setExp(v.map((x) => x.trim()).filter(Boolean))}
            renderInput={(p) => <TextField {...p} label="Uzmanlık alanları" helperText="Yazıp Enter'a basın (ör. altyapı, güvenlik, arayüz)" />} />
          <Box>
            <Typography variant="subtitle2" sx={{ mb: 1 }}>İzinler</Typography>
            {absences.data?.length === 0 && <Typography variant="body2" color="text.secondary">Kayıtlı izin yok.</Typography>}
            {absences.data?.map((a) => (
              <Stack key={a.id} direction="row" spacing={1} sx={{ alignItems: "center" }}>
                <BeachIcon fontSize="small" color="action" />
                <Typography variant="body2" sx={{ flex: 1 }}>{fmtDay(a.from)} – {fmtDay(a.to)} · {a.reason}</Typography>
                <IconButton size="small" onClick={() => del.mutate(a.id)} aria-label="İzni sil"><DeleteIcon fontSize="small" /></IconButton>
              </Stack>
            ))}
            <Stack direction={{ xs: "column", sm: "row" }} spacing={1} sx={{ mt: 1 }}>
              <TextField size="small" type="date" label="Başlangıç" value={from} onChange={(e) => setFrom(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
              <TextField size="small" type="date" label="Bitiş" value={to} onChange={(e) => setTo(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
              <TextField size="small" label="Neden" value={reason} onChange={(e) => setReason(e.target.value)} sx={{ flex: 1 }} />
              <Button variant="outlined" disabled={!from || !to || to < from || add.isPending} onClick={() => add.mutate()}>Ekle</Button>
            </Stack>
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Kapat</Button>
        <Button variant="contained" disabled={!capOk || save.isPending} onClick={() => save.mutate()}>Kaydet</Button>
      </DialogActions>
    </Dialog>
  );
}
