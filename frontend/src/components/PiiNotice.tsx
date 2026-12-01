import { useMemo } from "react";
import { Alert, Button } from "@mui/material";
import ShieldIcon from "@mui/icons-material/ShieldOutlined";
import { maskPii, PII_LABEL, scanPii } from "../pii";

const list = (xs: string[]) => (xs.length < 2 ? xs.join("") : `${xs.slice(0, -1).join(", ")} ve ${xs[xs.length - 1]}`);

// Yazılan metinde hassas kişisel veri varsa alanın altında uyarır ("KVKK veri kalkanı").
// Kaydedilirken sunucu zaten gizler; "Şimdi gizle" kullanıcının gönderilecek hâli görmesini sağlar.
export default function PiiNotice({ texts, onMask }: { texts: string[]; onMask?: (masked: string[]) => void }) {
  const found = useMemo(() => texts.flatMap(scanPii), [texts]);
  if (!found.length) return null;
  const secret = [...new Set(found.filter((f) => f.masked).map((f) => PII_LABEL[f.type]))];
  const phone = found.some((f) => f.type === "phone");
  if (!secret.length)
    return (
      <Alert severity="info" icon={<ShieldIcon />} sx={{ py: 0 }}>
        Telefon numarası paylaşıyorsunuz. Sadece talebi görebilen destek ekibi görür.
      </Alert>
    );
  return (
    <Alert severity="warning" icon={<ShieldIcon />}
      action={onMask && <Button color="inherit" size="small" onClick={() => onMask(texts.map(maskPii))}>Şimdi gizle</Button>}>
      Metinde <b>{list(secret)}</b> var. KVKK gereği kaydedilirken otomatik gizlenecek; destek ekibi sadece son hanelerini görür.
      {secret.includes("şifre") && " Şifrenizi kimseyle paylaşmanız gerekmez; gerekirse sıfırlama bağlantısı istenir."}
      {phone && " Telefon numarası olduğu gibi kalır."}
    </Alert>
  );
}
