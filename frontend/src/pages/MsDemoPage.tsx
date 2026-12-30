import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  Alert, Box, Button, Divider, List, ListItemButton, ListItemText, MenuItem, Stack, TextField, Typography,
} from "@mui/material";
import { AuthShell } from "../components/AuthShell";
import { msDemoUrl, type MsDemoKind } from "../sso";

// Deneme modu: Entra uygulama kaydı olmadan okul/kişisel Microsoft girişini yerelde denemek için.
// Sunucu geliştirme ortamında ve gerçek kayıt yokken buraya yönlendirir; seçilen hesap Microsoft'tan dönmüş gibi
// aynı kurallardan geçer (doğrulanmamış e-posta, şirket hesabı, katılma kodu…).
const PRESETS: { email: string; name: string; kind: MsDemoKind; note: string }[] = [
  { email: "ayse@ogr.ornek.edu.tr", name: "Ayşe Yılmaz", kind: "school", note: "Okul hesabı" },
  { email: "mehmet@ogr.ornek.edu.tr", name: "Mehmet Kaya", kind: "school", note: "Okul hesabı" },
  { email: "zeynep.deneme@outlook.com", name: "Zeynep Demir", kind: "personal", note: "Kişisel hesap (outlook.com)" },
  { email: "can@ogr.ornek.edu.tr", name: "Can Arslan", kind: "school_unverified", note: "Okul hesabı, e-postası doğrulanmamış" },
  { email: "ali@anka.com", name: "Ali (şirket)", kind: "school", note: "Şirket hesabının e-postası: reddedilmeli" },
];
const KINDS: [MsDemoKind, string][] = [["school", "Okul hesabı"], ["personal", "Kişisel hesap"], ["school_unverified", "Okul, e-posta doğrulanmamış"]];
const INTENT: Record<string, string> = { login: "Giriş", create: "Yeni çalışma alanı açma", join: "Koda katılma" };

export default function MsDemoPage() {
  const [params] = useSearchParams();
  const state = params.get("state") ?? "";
  const intent = params.get("intent") ?? "login";
  const [email, setEmail] = useState("");
  const [name, setName] = useState("");
  const [kind, setKind] = useState<MsDemoKind>("school");
  const go = (e: string, n: string, k: MsDemoKind) => { window.location.href = msDemoUrl(state, e, n, k); };
  const cancel = () => { window.location.href = `/api/auth/microsoft/callback?error=access_denied&state=${encodeURIComponent(state)}`; };
  const valid = /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim());

  return (
    <AuthShell title="Deneme hesabı seç" subtitle={`${INTENT[intent] ?? "Giriş"} · Microsoft yerine deneme modu`}>
      <Alert severity="info" sx={{ mb: 2 }}>
        Bu ekran sadece geliştirme ortamında görünür. Gerçek kurulumda burada Microsoft'un kendi giriş sayfası açılır.
      </Alert>
      {!state && <Alert severity="error" sx={{ mb: 2 }}>Giriş isteği bulunamadı. Giriş sayfasından baştan başlayın.</Alert>}
      <List dense sx={{ border: 1, borderColor: "divider", borderRadius: 1, mb: 2 }}>
        {PRESETS.map((p) => (
          <ListItemButton key={p.email} disabled={!state} onClick={() => go(p.email, p.name, p.kind)}>
            <ListItemText primary={`${p.name} · ${p.email}`} secondary={p.note} />
          </ListItemButton>
        ))}
      </List>
      <Divider sx={{ mb: 2 }}><Typography variant="caption" color="text.secondary">ya da kendin yaz</Typography></Divider>
      <Stack spacing={1.5}>
        <TextField size="small" label="E-posta" value={email} onChange={(e) => setEmail(e.target.value)} error={!!email && !valid} />
        <TextField size="small" label="Ad soyad" value={name} onChange={(e) => setName(e.target.value)} />
        <TextField size="small" select label="Hesap türü" value={kind} onChange={(e) => setKind(e.target.value as MsDemoKind)}>
          {KINDS.map(([k, l]) => <MenuItem key={k} value={k}>{l}</MenuItem>)}
        </TextField>
        <Box sx={{ display: "flex", gap: 1, justifyContent: "flex-end" }}>
          <Button onClick={cancel} disabled={!state}>İptal (vazgeçti)</Button>
          <Button variant="contained" disabled={!state || !valid} onClick={() => go(email.trim(), name.trim(), kind)}>Bu hesapla devam</Button>
        </Box>
      </Stack>
    </AuthShell>
  );
}
