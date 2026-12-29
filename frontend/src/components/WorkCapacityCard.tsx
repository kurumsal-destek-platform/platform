import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Box, Button, Card, CardContent, Chip, Stack, Typography } from "@mui/material";
import BeachIcon from "@mui/icons-material/BeachAccessOutlined";
import { useAuth } from "../auth";
import { api } from "../api";
import { fmtDay, type Absence } from "../assignment";
import { CapacityDialog } from "./TeamLoad";

// Profil > Çalışma: haftalık kapasite, uzmanlık ve izinler (akıllı atama bunları kullanır)
export default function WorkCapacityCard() {
  const { user, refreshMe } = useAuth();
  const [open, setOpen] = useState(false);
  const abs = useQuery({
    queryKey: ["absences", user?.id],
    queryFn: async () => (await api.get<Absence[]>(`/api/users/${user!.id}/absences`)).data,
    enabled: !!user,
  });
  if (!user) return null;
  const cap = user.weeklyCapacityPoints ?? 10;
  return (
    <Card>
      <CardContent>
        <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>Kapasite ve izinlerim</Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          Akıllı atama, kapasitesi dolan ya da izinli kişiye iş önermez. Uzmanlık alanların benzer işlerde öne çıkmanı sağlar.
        </Typography>
        <Stack spacing={1}>
          <Typography variant="body2">Haftalık kapasite: <b>{cap} puan</b> (sprintte {cap * 2})</Typography>
          <Box>
            {(user.expertise ?? []).length === 0
              ? <Typography variant="body2" color="text.secondary">Uzmanlık alanı eklenmemiş.</Typography>
              : <Stack direction="row" spacing={0.5} sx={{ flexWrap: "wrap", rowGap: 0.5 }}>{user.expertise!.map((e) => <Chip key={e} size="small" label={e} />)}</Stack>}
          </Box>
          <Stack direction="row" spacing={0.5} sx={{ flexWrap: "wrap", rowGap: 0.5 }}>
            {abs.data?.map((a) => <Chip key={a.id} size="small" variant="outlined" icon={<BeachIcon />} label={`${fmtDay(a.from)}–${fmtDay(a.to)} · ${a.reason}`} />)}
          </Stack>
        </Stack>
        <Button sx={{ mt: 2 }} variant="outlined" onClick={() => setOpen(true)}>Düzenle</Button>
      </CardContent>
      {open && (
        <CapacityDialog member={{ userId: user.id, name: user.fullName, weeklyCapacity: cap, expertise: user.expertise ?? [] }}
          onClose={() => { setOpen(false); abs.refetch(); void refreshMe(); }} />
      )}
    </Card>
  );
}
