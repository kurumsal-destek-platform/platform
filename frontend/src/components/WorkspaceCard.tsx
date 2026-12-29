import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Alert, Box, Button, Card, CardContent, Stack, TextField, Tooltip, Typography } from "@mui/material";
import CopyIcon from "@mui/icons-material/ContentCopy";
import { api, errorMessage } from "../api";

interface WorkspaceT { id: string; name: string; kind: string; isWorkspace: boolean; members: number; joinCodeActive: boolean; joinCodeCreatedAt?: string | null; canManage: boolean }

// Ayarlar > Çalışma alanı: grup çalışma alanının adı ve katılma kodu (docs/CALISMA-ALANI.md)
export default function WorkspaceCard() {
  const qc = useQueryClient();
  const [code, setCode] = useState<string | null>(null);
  const [name, setName] = useState<string | null>(null);
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const q = useQuery({ queryKey: ["workspace"], queryFn: async () => (await api.get<WorkspaceT>("/api/workspace")).data });
  const done = () => qc.invalidateQueries({ queryKey: ["workspace"] });
  const gen = useMutation({
    mutationFn: async () => (await api.post<{ code: string }>("/api/workspace/join-code")).data,
    onSuccess: (r) => { setCode(r.code); done(); }, onError: (e) => setMsg({ ok: false, text: errorMessage(e) }),
  });
  const off = useMutation({
    mutationFn: () => api.delete("/api/workspace/join-code"),
    onSuccess: () => { setCode(null); done(); setMsg({ ok: true, text: "Katılma kodu kapatıldı; artık kimse kodla katılamaz." }); },
  });
  const rename = useMutation({
    mutationFn: () => api.put("/api/workspace/name", { name }),
    onSuccess: () => { setName(null); done(); setMsg({ ok: true, text: "Ad güncellendi." }); }, onError: (e) => setMsg({ ok: false, text: errorMessage(e) }),
  });
  const w = q.data;
  if (!w?.isWorkspace) return null;
  const copy = async () => { if (code) { await navigator.clipboard?.writeText(code); setMsg({ ok: true, text: "Kod kopyalandı." }); } };

  return (
    <Card>
      <CardContent>
        <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>Grup çalışma alanı</Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          {w.members} üye. Grup arkadaşların Microsoft ile giriş → "Koda katıl" ile bu çalışma alanına girer. Her üye kendi ödev projesini açabilir.
        </Typography>
        {msg && <Alert severity={msg.ok ? "success" : "error"} sx={{ mb: 2 }} onClose={() => setMsg(null)}>{msg.text}</Alert>}
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1} sx={{ mb: 2 }}>
          <TextField size="small" label="Ad" value={name ?? w.name} onChange={(e) => setName(e.target.value)} disabled={!w.canManage} sx={{ flex: 1 }} />
          {w.canManage && <Button variant="outlined" disabled={name == null || name.trim().length < 2 || rename.isPending} onClick={() => rename.mutate()}>Kaydet</Button>}
        </Stack>
        <Typography variant="subtitle2">Katılma kodu</Typography>
        {code ? (
          <Box sx={{ my: 1 }}>
            <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
              <Typography sx={{ fontFamily: "monospace", fontSize: 22, letterSpacing: 2, fontWeight: 700 }}>{code}</Typography>
              <Tooltip title="Kopyala"><Button size="small" startIcon={<CopyIcon />} onClick={copy}>Kopyala</Button></Tooltip>
            </Stack>
            <Typography variant="caption" color="text.secondary">Kod sadece şimdi görünür (güvenlik için saklanmaz). Kaybedersen yenisini üret.</Typography>
          </Box>
        ) : (
          <Typography variant="body2" color="text.secondary" sx={{ my: 1 }}>
            {w.joinCodeActive ? `Etkin bir kod var (${w.joinCodeCreatedAt ? new Date(w.joinCodeCreatedAt).toLocaleDateString("tr-TR") : ""}). Görmek için yenisini üret; eskisi geçersiz olur.` : "Etkin kod yok."}
          </Typography>
        )}
        {w.canManage && (
          <Stack direction="row" spacing={1}>
            <Button variant="contained" disabled={gen.isPending} onClick={() => gen.mutate()}>{w.joinCodeActive ? "Yeni kod üret" : "Kod üret"}</Button>
            {w.joinCodeActive && <Button color="error" disabled={off.isPending} onClick={() => off.mutate()}>Kodu kapat</Button>}
          </Stack>
        )}
      </CardContent>
    </Card>
  );
}
