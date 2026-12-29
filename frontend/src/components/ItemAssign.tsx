import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Avatar, Box, Button, Card, Chip, Collapse, LinearProgress, Skeleton, Stack, Tooltip, Typography,
} from "@mui/material";
import AutoIcon from "@mui/icons-material/AutoAwesome";
import UndoIcon from "@mui/icons-material/Undo";
import { api, errorMessage } from "../api";
import {
  OUTCOME_LABEL, PART_LABELS, scoreLevel, scorePercent, SOURCE_LABEL,
  type AssignCandidate, type AssignmentHistoryRow, type AssignSuggestions,
} from "../assignment";
import { initials } from "../people";
import { avatarColor } from "../theme";

// İş penceresinde akıllı atama: önerilen kişiler + gerekçe + "Ata"; otomatik atandıysa etiket, neden ve "Geri al".
export default function ItemAssign({ itemKey, assigneeId, assigneeName, autoAssigned, canAssign, onChanged }: {
  itemKey: string; assigneeId?: string | null; assigneeName?: string | null; autoAssigned?: boolean;
  canAssign: boolean; onChanged: () => void;
}) {
  const qc = useQueryClient();
  const [show, setShow] = useState(!assigneeId);
  const [error, setError] = useState("");

  const sug = useQuery({
    queryKey: ["assignmentSuggestions", itemKey],
    queryFn: async () => (await api.get<AssignSuggestions>(`/api/items/${itemKey}/assignment-suggestions`)).data,
    enabled: show,
  });
  const hist = useQuery({
    queryKey: ["assignmentHistory", itemKey],
    queryFn: async () => (await api.get<AssignmentHistoryRow[]>(`/api/items/${itemKey}/assignment-history`)).data,
    enabled: !!autoAssigned,
  });
  const done = () => {
    setError("");
    qc.invalidateQueries({ queryKey: ["assignmentSuggestions", itemKey] });
    qc.invalidateQueries({ queryKey: ["assignmentHistory", itemKey] });
    onChanged();
  };
  const assign = useMutation({
    mutationFn: (userId: string) => api.put(`/api/items/${itemKey}/assignee`, { assigneeId: userId }),
    onSuccess: () => { setShow(false); done(); }, onError: (e) => setError(errorMessage(e)),
  });
  const undo = useMutation({
    mutationFn: () => api.post(`/api/items/${itemKey}/undo-auto-assign`),
    onSuccess: () => { setShow(true); done(); }, onError: (e) => setError(errorMessage(e)),
  });

  if (sug.data?.mode === "off" && !autoAssigned) return null;
  const autoRow = hist.data?.find((h) => h.outcome === "auto");

  return (
    <Box>
      {error && <Alert severity="error" sx={{ mb: 1 }} onClose={() => setError("")}>{error}</Alert>}
      {autoAssigned && (
        <Alert severity="info" icon={<AutoIcon />} sx={{ mb: 1 }}
          action={canAssign && (
            <Button color="inherit" size="small" startIcon={<UndoIcon />} disabled={undo.isPending} onClick={() => undo.mutate()}>Geri al</Button>
          )}>
          <Typography variant="body2"><b>Otomatik atandı:</b> {assigneeName}</Typography>
          {autoRow?.reasons?.length ? (
            <Typography variant="caption" color="text.secondary">
              {autoRow.reasons.join(" · ")}{autoRow.score != null && ` · puan ${scorePercent(autoRow.score)}/100`}
            </Typography>
          ) : null}
        </Alert>
      )}

      <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1 }}>
        <AutoIcon color="primary" fontSize="small" />
        <Typography variant="subtitle2">Kime atanmalı?</Typography>
        <Box sx={{ flex: 1 }} />
        {assigneeId && (
          <Button size="small" onClick={() => setShow((s) => !s)}>{show ? "Gizle" : "Önerileri gör"}</Button>
        )}
      </Stack>

      <Collapse in={show} unmountOnExit>
        {sug.isLoading && <Skeleton variant="rounded" height={110} />}
        {sug.error && <Alert severity="warning">{errorMessage(sug.error)}</Alert>}
        {sug.data && (
          <>
            <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 1 }}>
              {sug.data.explanation}
              {sug.data.source && ` · benzer işler: ${SOURCE_LABEL[sug.data.source] ?? sug.data.source}`}
            </Typography>
            {sug.data.candidates.length === 0 && (
              <Alert severity="info" sx={{ mb: 1 }}>Uygun aday yok. Aşağıda kimin neden elendiği görünüyor.</Alert>
            )}
            <Stack direction={{ xs: "column", md: "row" }} spacing={1.5}>
              {sug.data.candidates.slice(0, 3).map((c, i) => (
                <CandidateCard key={c.userId} c={c} best={i === 0} minScore={sug.data!.autoRule?.minScore}
                  current={assigneeId === c.userId} canAssign={canAssign} busy={assign.isPending}
                  onAssign={() => assign.mutate(c.userId)} />
              ))}
            </Stack>
            {sug.data.eliminated.length > 0 && (
              <Stack direction="row" spacing={0.75} sx={{ mt: 1, flexWrap: "wrap", rowGap: 0.75, alignItems: "center" }}>
                <Typography variant="caption" color="text.secondary">Aday olmayanlar:</Typography>
                {sug.data.eliminated.map((e) => (
                  <Chip key={e.userId} size="small" variant="outlined" label={`${e.name} · ${e.reason}`} />
                ))}
              </Stack>
            )}
          </>
        )}
      </Collapse>
      {hist.data && hist.data.length > 0 && !show && !autoAssigned && (
        <Typography variant="caption" color="text.secondary">{OUTCOME_LABEL[hist.data[0].outcome]}</Typography>
      )}
    </Box>
  );
}

function CandidateCard({ c, best, minScore, current, canAssign, busy, onAssign }: {
  c: AssignCandidate; best: boolean; minScore?: number; current: boolean; canAssign: boolean; busy: boolean; onAssign: () => void;
}) {
  const lv = scoreLevel(c.score, minScore);
  const pct = scorePercent(c.score);
  return (
    <Card variant="outlined" sx={{ flex: 1, p: 1.5, borderColor: best ? "primary.main" : undefined, borderWidth: best ? 2 : 1 }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
        <Avatar sx={{ width: 30, height: 30, fontSize: 12, bgcolor: avatarColor(c.name) }}>{initials(c.name)}</Avatar>
        <Box sx={{ flex: 1, minWidth: 0 }}>
          <Typography variant="body2" sx={{ fontWeight: 600 }} noWrap>{c.name}</Typography>
          <Chip size="small" color={lv.color} label={lv.label} sx={{ height: 18, fontSize: 11 }} />
        </Box>
        <Tooltip title="Mutlak puan (0–100): adaylardan bağımsız. Zayıf adaylar arasında en iyisi de zayıf görünür.">
          <Typography variant="h6" color={best ? "primary" : "text.secondary"}>{pct}</Typography>
        </Tooltip>
      </Stack>
      <Stack spacing={0.5} sx={{ my: 1 }}>
        {PART_LABELS.map(([k, label, w]) => (
          <Tooltip key={k} title={`${label}: ${scorePercent(c.parts[k])}/100 · ağırlık %${Math.round(w * 100)}`}>
            <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
              <Typography variant="caption" sx={{ width: 92, color: "text.secondary" }}>{label}</Typography>
              <LinearProgress variant="determinate" value={scorePercent(c.parts[k])} sx={{ flex: 1, height: 4, borderRadius: 2 }} />
            </Stack>
          </Tooltip>
        ))}
      </Stack>
      <Stack spacing={0.25} sx={{ mb: 1 }}>
        {c.reasons.map((r) => <Typography key={r} variant="caption" color="text.secondary">• {r}</Typography>)}
      </Stack>
      {canAssign && (
        <Button size="small" fullWidth variant={best ? "contained" : "outlined"} disabled={current || busy} onClick={onAssign}>
          {current ? "Atanmış" : "Ata"}
        </Button>
      )}
    </Card>
  );
}
