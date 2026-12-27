import { useEffect, useRef, useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { Alert, Box, Button, Checkbox, CircularProgress, Collapse, FormControlLabel, Link, Skeleton, Stack, Typography } from "@mui/material";
import DownloadIcon from "@mui/icons-material/FileDownloadOutlined";
import CopyIcon from "@mui/icons-material/ContentCopyOutlined";
import { api, errorMessage } from "../api";
import { groupSecret, recoveryFile } from "../mfa";
import { useAuth } from "../auth";
import CodeInput from "./CodeInput";
import { CopyButton, copyText, ErrorState } from "./ui";

export function RecoveryCodes({ codes, onDone, doneLabel = "Bitir" }: { codes: string[]; onDone: () => void; doneLabel?: string }) {
  const { user } = useAuth();
  const [saved, setSaved] = useState(false);
  const [copied, setCopied] = useState(false);
  const download = () => {
    const url = URL.createObjectURL(new Blob([recoveryFile(codes, user?.email)], { type: "text/plain;charset=utf-8" }));
    const a = document.createElement("a");
    a.href = url; a.download = "esenn-kurtarma-kodlari.txt"; a.click();
    setTimeout(() => URL.revokeObjectURL(url), 2000);
  };
  return (
    <Stack spacing={2}>
      <Alert severity="warning">
        Telefonunuza ulaşamazsanız hesabınıza bu kodlarla girersiniz. Her kod bir kez çalışır ve bu ekran kapanınca <b>bir daha gösterilmez</b>.
      </Alert>
      <Box component="ul" aria-label="Kurtarma kodları" sx={{ listStyle: "none", m: 0, p: 2, borderRadius: 2, bgcolor: "action.hover", display: "grid", gridTemplateColumns: "1fr 1fr", gap: 1, fontFamily: "ui-monospace, Consolas, monospace", fontSize: 15 }}>
        {codes.map((c) => <li key={c}>{c}</li>)}
      </Box>
      <Stack direction="row" spacing={1} sx={{ flexWrap: "wrap", rowGap: 1 }}>
        <Button variant="outlined" startIcon={<DownloadIcon />} onClick={download}>Dosya olarak indir</Button>
        <Button variant="outlined" startIcon={<CopyIcon />} onClick={async () => setCopied(await copyText(codes.join("\n")))}>{copied ? "Kopyalandı" : "Kopyala"}</Button>
      </Stack>
      <FormControlLabel control={<Checkbox checked={saved} onChange={(e) => setSaved(e.target.checked)} />} label="Kodları güvenli bir yere kaydettim" />
      <Box><Button variant="contained" disabled={!saved} onClick={onDone}>{doneLabel}</Button></Box>
    </Stack>
  );
}

// Kurulum: QR → 6 haneli kod → kurtarma kodları. Profilde ve zorunlu kurulum ekranında aynı bileşen kullanılır.
export default function MfaSetup({ onDone, onLock }: { onDone: () => void; onLock?: (locked: boolean) => void }) {
  const [qr, setQr] = useState("");
  const [manual, setManual] = useState(false);
  const [code, setCode] = useState("");
  const [codes, setCodes] = useState<string[] | null>(null);

  const setup = useMutation({ mutationFn: async () => (await api.post<{ secret: string; otpauthUri: string }>("/api/auth/mfa/setup")).data });
  const enable = useMutation({
    mutationFn: async (c: string) => (await api.post<{ recoveryCodes: string[] }>("/api/auth/mfa/enable", { code: c })).data,
    onSuccess: (d) => { onLock?.(true); setCodes(d.recoveryCodes); },
    onError: () => setCode(""),
  });
  // Her istek yeni anahtar üretir; ikinci bir istek ekrandaki QR'ı geçersiz kılardı
  const asked = useRef(false);
  useEffect(() => { if (!asked.current) { asked.current = true; setup.mutate(); } }, []);   // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!setup.data) return;
    let live = true;
    // QR tarayıcıda çizilir: anahtar dış bir servise gitmez
    import("qrcode").then((m) => m.default.toDataURL(setup.data!.otpauthUri, { width: 400, margin: 1, errorCorrectionLevel: "M" })).then((u) => { if (live) setQr(u); });
    return () => { live = false; };
  }, [setup.data]);

  if (codes) return <RecoveryCodes codes={codes} onDone={() => { onLock?.(false); onDone(); }} />;
  if (setup.error) return <ErrorState error={setup.error} onRetry={() => setup.mutate()} />;
  return (
    <Stack spacing={2.5}>
      <Box>
        <Typography sx={{ fontWeight: 700 }}>1. Uygulamayla QR kodu okutun</Typography>
        <Typography variant="body2" color="text.secondary">Microsoft Authenticator, Google Authenticator ya da benzeri bir uygulama kullanabilirsiniz.</Typography>
      </Box>
      <Box sx={{ width: 200, height: 200, p: 1, bgcolor: "#fff", borderRadius: 2, border: 1, borderColor: "divider", alignSelf: "center" }}>
        {qr ? <Box component="img" src={qr} alt="Doğrulama uygulamasıyla okutulacak QR kod" sx={{ width: "100%", height: "100%", display: "block" }} /> : <Skeleton variant="rounded" width="100%" height="100%" />}
      </Box>
      <Box sx={{ textAlign: "center" }}>
        <Link component="button" type="button" variant="body2" onClick={() => setManual((m) => !m)} aria-expanded={manual}>QR okutamıyorum, anahtarı elle gireceğim</Link>
        <Collapse in={manual}>
          {setup.data && (
            <Stack direction="row" spacing={0.5} sx={{ alignItems: "center", justifyContent: "center", mt: 1 }}>
              <Box component="code" sx={{ wordBreak: "break-word" }}>{groupSecret(setup.data.secret)}</Box>
              <CopyButton text={setup.data.secret} label="Anahtarı kopyala" />
            </Stack>
          )}
        </Collapse>
      </Box>
      <Box>
        <Typography sx={{ fontWeight: 700, mb: 1 }}>2. Uygulamada görünen kodu yazın</Typography>
        {enable.error && <Alert severity="error" sx={{ mb: 1.5 }}>{errorMessage(enable.error)}</Alert>}
        <CodeInput value={code} onChange={setCode} onComplete={(c) => enable.mutate(c)} disabled={enable.isPending} error={!!enable.error} autoFocus={false} label="6 haneli kod" />
        {enable.isPending && <CircularProgress size={20} sx={{ mt: 1.5 }} aria-label="Kod doğrulanıyor" />}
      </Box>
    </Stack>
  );
}
