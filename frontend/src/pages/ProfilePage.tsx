import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Alert, Avatar, Box, Button, Stack, Tab, Tabs, Typography } from "@mui/material";
import { useAuth } from "../auth";
import { downloadFile, errorMessage, roleLine } from "../api";
import { initials } from "../people";
import { MyBadges } from "../components/Badges";
import { resetTour } from "../tour";
import { avatarColor } from "../theme";
import AppearanceCard from "../components/AppearanceCard";
import { MfaCard, PasswordCard, SessionsCard } from "../components/SecurityCards";
import { Section } from "../components/ui";
import WorkCapacityCard from "../components/WorkCapacityCard";

const TABS = [["genel", "Genel"], ["calisma", "Çalışma"], ["guvenlik", "Güvenlik"], ["gorunum", "Görünüm"], ["veri", "Verilerim"]] as const;

export default function ProfilePage() {
  const { user } = useAuth();
  const [params, setParams] = useSearchParams();
  const tab = TABS.some(([k]) => k === params.get("tab")) ? params.get("tab")! : "genel";
  return (
    <Box sx={{ maxWidth: 760 }}>
      <Stack direction="row" spacing={2} sx={{ alignItems: "center", mb: 2 }}>
        <Avatar sx={{ width: 60, height: 60, fontSize: 22, fontWeight: 700, color: "#fff", bgcolor: avatarColor(user?.fullName) }}>{initials(user?.fullName)}</Avatar>
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="h5" component="h1">{user?.fullName}</Typography>
          <Typography variant="body2" color="text.secondary" sx={{ overflowWrap: "anywhere" }}>{user?.email}</Typography>
        </Box>
      </Stack>
      <Tabs value={tab} onChange={(_, v) => setParams(v === "genel" ? {} : { tab: v }, { replace: true })} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 3, borderBottom: 1, borderColor: "divider" }}>
        {TABS.map(([k, l]) => <Tab key={k} value={k} label={l} />)}
      </Tabs>
      {tab === "genel" && <General />}
      {tab === "calisma" && <WorkCapacityCard />}
      {tab === "guvenlik" && <Stack spacing={2}><MfaCard /><PasswordCard /><SessionsCard /></Stack>}
      {tab === "gorunum" && <AppearanceCard />}
      {tab === "veri" && <MyData />}
    </Box>
  );
}

function General() {
  const { user } = useAuth();
  const rows: [string, string | null | undefined][] = [
    [user?.tenantKind === "workspace" ? "Çalışma alanı" : "Şirket", user?.tenantName], ["Rol", roleLine(user?.role)], ["Departman", user?.department ?? "Belirtilmemiş"],
    ["Son giriş", user?.lastLoginAt ? new Date(user.lastLoginAt).toLocaleString("tr-TR") : "—"],
  ];
  return (
    <Stack spacing={2}>
      <Section title="Hesap" hint="Rol ve departmanınızı yöneticiniz değiştirebilir.">
        <Box component="dl" sx={{ m: 0, display: "grid", gridTemplateColumns: { xs: "1fr", sm: "140px 1fr" }, rowGap: { xs: 0.25, sm: 1.25 } }}>
          {rows.map(([k, v]) => [
            <Typography key={k} component="dt" variant="body2" color="text.secondary">{k}</Typography>,
            <Typography key={k + "v"} component="dd" variant="body2" sx={{ m: 0, mb: { xs: 1, sm: 0 }, fontWeight: 600 }}>{v}</Typography>,
          ])}
        </Box>
      </Section>
      <MyBadges userId={user?.id} />
      <Section title="Tanıtım turu" hint="Yeni özellikleri bir dakikada gösterir."
        action={<Button onClick={() => { if (user) { resetTour(user.id); window.location.assign("/"); } }}>Turu başlat</Button>} />
    </Stack>
  );
}

function MyData() {
  const [busy, setBusy] = useState(false);
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const run = async () => {
    setBusy(true); setMsg(null);
    try { setMsg({ ok: true, text: `${await downloadFile("/api/privacy/me/export", "verilerim.json")} indirildi.` }); }
    catch (err) { setMsg({ ok: false, text: errorMessage(err) }); } finally { setBusy(false); }
  };
  return (
    <Section title="Kişisel verilerim (KVKK)" hint="Profiliniz, açtığınız talepler, mesajlarınız ve asistana sorduklarınız tek dosyada iner. Hesabınızın silinmesi için şirket yöneticinize başvurun.">
      {msg && <Alert severity={msg.ok ? "success" : "error"} sx={{ mb: 2 }}>{msg.text}</Alert>}
      <Button variant="outlined" onClick={run} disabled={busy}>{busy ? "Hazırlanıyor…" : "Verilerimi indir"}</Button>
    </Section>
  );
}
