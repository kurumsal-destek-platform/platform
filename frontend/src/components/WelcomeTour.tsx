import { useEffect, useState, type ReactNode } from "react";
import { Box, Button, Dialog, DialogActions, DialogContent, Typography, useMediaQuery, useTheme } from "@mui/material";
import { useAuth } from "../auth";
import { isManagerRole, isSupportRole } from "../api";
import { shortcutLabel } from "../platform";
import { markTour, tourSeen } from "../tour";
import { Trail, Wings } from "./Trail";

interface Step { short: string; title: string; body: ReactNode }

// İlk girişte kısa tanıtım. Role göre içerik değişir; bir kez gösterilir (Profil'den tekrar açılabilir).
export default function WelcomeTour() {
  const { user } = useAuth();
  const phone = useMediaQuery(useTheme().breakpoints.down("sm"));
  const [open, setOpen] = useState(false);
  const [i, setI] = useState(0);
  useEffect(() => { if (user && !tourSeen(user.id)) setOpen(true); }, [user]);
  if (!user || !open) return null;
  const support = isSupportRole(user.role), manager = isManagerRole(user.role);

  const steps: Step[] = [
    { short: "Türler", title: `Hoş geldiniz, ${user.fullName.split(" ")[0]}`, body: <>Yeni talepte önce <b>türünü</b> seçersiniz; form sadece o konuda gereken bilgileri sorar. Hata ekranınız varsa <b>Ctrl+V</b> ile yapıştırın, hata mesajını biz okuruz.</> },
    { short: "Takip", title: "Talebiniz nerede, hep belli", body: "Her talebin yolu noktalı bir iz olarak görünür. Dolu çizgi geçilen adımları, kelebek şu anki durağı gösterir." },
    { short: "Onaylar", title: manager ? "Onaylar cebinizde" : "Onay isteyen talepler", body: manager ? <>Karar bekleyen talepler <b>Onaylarım</b>'da toplanır ve menüde sayısı görünür. Telefondan tek dokunuşla onaylayın; reddederken kısa bir gerekçe yazın.</> : <>Donanım ya da lisans gibi talepler önce yöneticinize gider. Kimde beklediğini ve kararı talebin içinde görürsünüz.</> },
    ...(support ? [{ short: "Tekrarlar", title: "Aynı sorunu bir kez çözün", body: <><b>Tekrarlayan sorunlar</b> benzer talepleri kendiliğinden toplar. Tek tıkla problem kaydı oluşturun, projeye görev açın, geçici çözümü herkese duyurun.</> }] : []),
    { short: "Arama", title: "Sorar gibi arayın", body: <><b>{shortcutLabel}</b> ile her şeyi arayın. Yazıya <b>?</b> ile başlarsanız cümleniz filtreye dönüşür: “geçen ay muhasebede SLA'yı aşan talepler”.</> },
  ];
  const close = () => { markTour(user.id); setOpen(false); setI(0); };
  const s = steps[i], last = i === steps.length - 1;

  return (
    <Dialog open onClose={close} fullWidth maxWidth="xs" fullScreen={phone} aria-labelledby="tur-basligi" aria-describedby="tur-metni">
      <DialogContent sx={{ pt: 4, minHeight: 290 }}>
        <Box sx={{ color: "secondary.main", mb: 2 }}><Wings size={44} /></Box>
        <Typography id="tur-basligi" variant="h5" component="h2">{s.title}</Typography>
        <Typography id="tur-metni" aria-live="polite" color="text.secondary" sx={{ mt: 1, mb: 3, minHeight: 96 }}>{s.body}</Typography>
        <Trail compact stages={steps.map((x, j) => ({ label: x.short, state: j < i ? "done" : j === i ? "current" : "todo" }))} />
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2.5 }}>
        {!last && <Button onClick={close} color="inherit">Turu geç</Button>}
        <Box sx={{ flex: 1 }} />
        {i > 0 && <Button onClick={() => setI(i - 1)}>Geri</Button>}
        <Button variant="contained" autoFocus onClick={() => (last ? close() : setI(i + 1))}>{last ? "Başla" : "İleri"}</Button>
      </DialogActions>
    </Dialog>
  );
}
