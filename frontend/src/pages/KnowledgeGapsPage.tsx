import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Alert, Box, Button, Card, CardContent, Chip, CircularProgress, Stack, Typography } from "@mui/material";
import AutoIcon from "@mui/icons-material/AutoAwesome";
import QuestionIcon from "@mui/icons-material/HelpOutlined";
import TicketIcon from "@mui/icons-material/SupportAgentOutlined";
import { StatCard } from "../components/charts";
import { EmptyState, ErrorState, PageHeader, PageSkeleton } from "../components/ui";
import { api, errorMessage, timeAgo, type KnowledgeGap, type KnowledgeGapsResponse } from "../api";

// Bilgi boşluğu radarı: asistanın cevaplayamadığı ve makalesi olmayan konular
export default function KnowledgeGapsPage() {
  const q = useQuery({
    queryKey: ["knowledgeGaps"],
    queryFn: async () => (await api.get<KnowledgeGapsResponse>("/api/insights/knowledge-gaps")).data,
  });
  const stats = q.data?.stats;

  return (
    <Box>
      <PageHeader title="Bilgi boşlukları" description="Asistanın cevaplayamadığı ve makalesi olmadığı için talebe dönüşen konular. Tek tıkla geçmiş çözümlerden makale taslağı yazdırın." />

      {stats && (
        <Box sx={{ mb: 3, display: "grid", gap: 1.5, gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(4, 1fr)" } }}>
          <StatCard label="Asistana sorulan (60 gün)" value={stats.totalQuestions} />
          <StatCard label="Cevaplanamayan" value={stats.unanswered} color={stats.unanswered ? "error.main" : undefined} />
          <StatCard label="Cevaplama oranı" value={`%${stats.answerRate}`} />
          <StatCard label="Tespit edilen boşluk" value={q.data!.gaps.length} />
        </Box>
      )}

      {q.data && (
        <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 2 }}>
          {q.data.mode === "semantic"
            ? "Analiz: anlamsal (yerel yapay zekâ ile taleplerin bilgi bankasında karşılanıp karşılanmadığı kontrol edildi)"
            : "Analiz: güvenli mod (yapay zekâ servisine ulaşılamadı; sadece asistanın cevaplayamadığı sorulara dayanılıyor)"}
        </Typography>
      )}
      <ErrorState error={q.error} onRetry={() => q.refetch()} />
      {q.isLoading && <PageSkeleton />}
      {q.data?.gaps.length === 0 && <Card><EmptyState title="Belirgin bir bilgi boşluğu yok" body="Çalışanların soruları bilgi bankasında karşılığını buluyor." /></Card>}

      <Stack spacing={2}>
        {q.data?.gaps.map((g, i) => <GapCard key={g.topic + i} g={g} rank={i + 1} />)}
      </Stack>
    </Box>
  );
}

function GapCard({ g, rank }: { g: KnowledgeGap; rank: number }) {
  const nav = useNavigate();
  const qc = useQueryClient();
  const [error, setError] = useState("");
  const draft = useMutation({
    mutationFn: async () => (await api.post<{ id: string; aiGenerated: boolean }>("/api/insights/knowledge-gaps/draft",
      { topic: g.topic, questionIds: g.questionIds, ticketIds: g.ticketIds }, { timeout: 120000 })).data,
    onSuccess: (r) => {
      qc.invalidateQueries({ queryKey: ["knowledgeGaps"] });
      qc.invalidateQueries({ queryKey: ["articles"] });
      nav(`/kb?article=${r.id}${r.aiGenerated ? "&ai=1" : ""}`);
    },
    onError: (e) => setError(errorMessage(e)),
  });
  const heat = g.score >= 8 ? "error" : g.score >= 4 ? "warning" : "info";

  return (
    <Card sx={{ borderLeft: 4, borderLeftColor: `${heat}.main` }}>
      <CardContent>
        <Stack direction={{ xs: "column", md: "row" }} spacing={2}>
          <Box sx={{ flex: 1, minWidth: 0 }}>
            <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
              <Chip size="small" color={heat} label={`#${rank}`} />
              <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>{g.topic}</Typography>
            </Stack>
            <Stack direction="row" spacing={1} sx={{ my: 1, flexWrap: "wrap", rowGap: 0.5 }}>
              {g.questionCount > 0 && <Chip size="small" icon={<QuestionIcon />} label={`${g.questionCount} cevapsız soru`} />}
              {g.ticketCount > 0 && <Chip size="small" icon={<TicketIcon />} label={`${g.ticketCount} talep açıldı`} />}
              <Chip size="small" variant="outlined" label={`${g.affectedUsers} kişi`} />
              {g.supportHours > 0 && <Chip size="small" variant="outlined" label={`${g.supportHours} saat destek emeği`} />}
              {g.hasKnownFix && <Chip size="small" color="success" variant="outlined" label="Bilinen çözüm var" />}
              <Chip size="small" variant="outlined" label={`son: ${timeAgo(g.lastAt)}`} />
            </Stack>
            <Stack spacing={0.5}>
              {g.samples.map((s) => (
                <Typography key={s.id} variant="body2" color="text.secondary">
                  {s.kind === "question" ? "Soru:" : "Talep:"} {s.text} <Typography component="span" variant="caption">— {s.userName}</Typography>
                  {s.resolution && <Typography component="span" variant="caption" color="success.main"> · çözüm: {s.resolution}</Typography>}
                </Typography>
              ))}
            </Stack>
            {error && <Alert severity="error" sx={{ mt: 1 }}>{error}</Alert>}
          </Box>
          <Stack spacing={1} sx={{ justifyContent: "center", minWidth: 220 }}>
            <Button variant="contained" startIcon={draft.isPending ? <CircularProgress size={16} color="inherit" /> : <AutoIcon />}
              disabled={draft.isPending} onClick={() => draft.mutate()}>
              {draft.isPending ? "Yapay zekâ yazıyor…" : "Makale taslağı yaz"}
            </Button>
            <Typography variant="caption" color="text.secondary" sx={{ textAlign: "center" }}>
              {g.ticketCount > 0 ? `Yayınlanırsa bu konudaki talepler azalır` : "Asistan bu soruları cevaplayabilir hale gelir"}
            </Typography>
          </Stack>
        </Stack>
      </CardContent>
    </Card>
  );
}
