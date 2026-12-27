import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, IconButton, MenuItem, Stack, Switch, TextField, Typography,
} from "@mui/material";
import ShieldIcon from "@mui/icons-material/SecurityOutlined";
import KeyIcon from "@mui/icons-material/KeyOutlined";
import DeleteIcon from "@mui/icons-material/DeleteOutlined";
import AddIcon from "@mui/icons-material/Add";
import ClockIcon from "@mui/icons-material/HistoryOutlined";
import { useAuth } from "../auth";
import { api, errorMessage, ROLE_LABEL, timeAgo, type SsoT, type UserLite } from "../api";
import { entraAuthority, entraTenant, splitDomains } from "../sso";
import { CopyButton, ErrorState, ListSkeleton, Section } from "./ui";

// "Tüm kullanıcılar için MFA zorunlu"
export function MfaPolicyCard() {
  const { user, refreshMe } = useAuth();
  const nav = useNavigate();
  const qc = useQueryClient();
  const [ask, setAsk] = useState(false);
  const users = useQuery({ queryKey: ["users", "all"], queryFn: async () => (await api.get<UserLite[]>("/api/users", { params: { all: true } })).data });
  const missing = (users.data ?? []).filter((u) => u.isActive && !u.mfaEnabled && !u.invited).length;
  const m = useMutation({
    mutationFn: async (require: boolean) => (await api.put<{ requireMfa: boolean; usersWithoutMfa: number }>("/api/auth/mfa/policy", { require })).data,
    onSuccess: async () => { setAsk(false); await refreshMe(); qc.invalidateQueries({ queryKey: ["users"] }); },
  });
  const on = !!user?.tenantRequiresMfa;
  return (
    <Section icon={<ShieldIcon />} title="İki adımlı doğrulama" hint="Açtığınızda, henüz kurmamış kullanıcılar bir sonraki işlemlerinde kurulum ekranına yönlendirilir.">
      {m.error && !ask && <Alert severity="error" sx={{ mb: 1.5 }}>{errorMessage(m.error)}</Alert>}
      <FormControlLabel label="Tüm kullanıcılar için zorunlu" control={<Switch checked={on} disabled={m.isPending || (!on && !user?.mfaEnabled)} onChange={(e) => (e.target.checked ? setAsk(true) : m.mutate(false))} />} />
      {users.data && <Typography variant="body2" color="text.secondary">{missing ? `${missing} kullanıcı henüz kurmadı.` : "Bütün kullanıcılar kurdu."}</Typography>}
      {!on && !user?.mfaEnabled && <Alert severity="info" sx={{ mt: 1.5 }} action={<Button color="inherit" size="small" onClick={() => nav("/profile?tab=guvenlik")}>Şimdi kur</Button>}>Zorunlu tutmadan önce kendi hesabınızda açmanız gerekir; böylece dışarıda kalmazsınız.</Alert>}
      <Dialog open={ask} onClose={() => setAsk(false)} maxWidth="xs">
        <DialogTitle>Herkes için zorunlu olsun mu?</DialogTitle>
        <DialogContent>
          {m.error && <Alert severity="error" sx={{ mb: 1.5 }}>{errorMessage(m.error)}</Alert>}
          <Typography variant="body2">{missing ? `${missing} kullanıcı, kurulumu bitirene kadar başka bir ekranı açamaz. Önceden haber vermenizi öneririz.` : "Bütün kullanıcılar zaten kurdu; kimse etkilenmez."}</Typography>
        </DialogContent>
        <DialogActions><Button onClick={() => setAsk(false)}>Vazgeç</Button><Button variant="contained" disabled={m.isPending} onClick={() => m.mutate(true)}>Zorunlu tut</Button></DialogActions>
      </Dialog>
    </Section>
  );
}

interface TestResult { ok: boolean; message?: string; issuer?: string; signingKeys?: number; secretReadable?: boolean }

// Microsoft Entra ID (ya da başka OIDC) bağlantısı
export function IdentityCard() {
  const qc = useQueryClient();
  const q = useQuery({ queryKey: ["ssoSettings"], queryFn: async () => (await api.get<SsoT>("/api/admin/sso")).data, refetchOnWindowFocus: false });
  const [f, setF] = useState<SsoT | null>(null);
  const [secret, setSecret] = useState("");
  const [saved, setSaved] = useState(false);
  useEffect(() => { if (q.data) setF(structuredClone(q.data)); }, [q.data]);
  const body = () => ({ ...f, allowedDomains: splitDomains(f!.allowedDomains).join(","), clientSecret: secret || null });
  const save = useMutation({
    mutationFn: async () => (await api.put<SsoT>("/api/admin/sso", body())).data,
    onSuccess: (d) => { qc.setQueryData(["ssoSettings"], d); setSecret(""); setSaved(true); },
  });
  const test = useMutation({ mutationFn: async () => (await api.post<TestResult>("/api/admin/sso/test")).data });
  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />;
  if (!f) return <ListSkeleton rows={3} />;
  const set = (p: Partial<SsoT>) => { setF({ ...f, ...p }); setSaved(false); test.reset(); };
  const entra = f.provider === "entra";
  const dirty = !!secret || JSON.stringify({ ...f, allowedDomains: splitDomains(f.allowedDomains) }) !== JSON.stringify({ ...q.data, allowedDomains: splitDomains(q.data!.allowedDomains) });
  const setMap = (i: number, p: Partial<{ group: string; role: string }>) => set({ groupRoleMap: f.groupRoleMap.map((r, j) => (j === i ? { ...r, ...p } : r)) });

  return (
    <Section icon={<KeyIcon />} title="Kurumsal giriş" hint="Çalışanlar Microsoft hesaplarıyla girer; ayrı şifre tutmazlar." action={<Chip size="small" color={q.data?.enabled ? "success" : "default"} label={q.data?.enabled ? "Açık" : "Kapalı"} />}>
      <Stack component="form" spacing={2.5} onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
        <Stack direction="row" spacing={0.5} sx={{ alignItems: "center", p: 1.5, borderRadius: 2, bgcolor: "action.hover" }}>
          <Box sx={{ flex: 1, minWidth: 0 }}>
            <Typography variant="body2" sx={{ fontWeight: 600 }}>Yönlendirme adresi (Redirect URI)</Typography>
            <Typography variant="body2" sx={{ overflowWrap: "anywhere", fontFamily: "ui-monospace, monospace", fontSize: 13 }}>{f.redirectUri}</Typography>
            <Typography variant="body2" color="text.secondary">{entra ? "Entra yönetim merkezindeki uygulama kaydınıza “Web” türünde ekleyin." : "Sağlayıcınızdaki uygulama kaydına ekleyin."}</Typography>
          </Box>
          <CopyButton text={f.redirectUri ?? ""} label="Yönlendirme adresini kopyala" />
        </Stack>
        <TextField select label="Sağlayıcı" value={f.provider} onChange={(e) => set({ provider: e.target.value as SsoT["provider"], authority: "" })}>
          <MenuItem value="entra">Microsoft Entra ID</MenuItem><MenuItem value="oidc">Diğer (OpenID Connect)</MenuItem>
        </TextField>
        {entra
          ? <TextField label="Dizin (kiracı) kimliği" value={entraTenant(f.authority)} onChange={(e) => set({ authority: entraAuthority(e.target.value) })} placeholder="00000000-0000-0000-0000-000000000000" helperText="Entra'da uygulama kaydının özet sayfasında yazar." />
          : <TextField label="Yetkili adresi (authority)" value={f.authority} onChange={(e) => set({ authority: e.target.value })} placeholder="https://kimlik.sirketiniz.com" />}
        <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
          <TextField fullWidth label="Uygulama (istemci) kimliği" value={f.clientId} onChange={(e) => set({ clientId: e.target.value })} />
          <TextField fullWidth type="password" label="İstemci gizli anahtarı" value={secret} onChange={(e) => { setSecret(e.target.value); setSaved(false); }} autoComplete="new-password"
            helperText={f.hasSecret ? "Kayıtlı. Değiştirmek için yenisini yazın." : "Şifreli saklanır, bir daha gösterilmez."} />
        </Stack>
        <TextField label="Şirket alan adları" value={f.allowedDomains} onChange={(e) => set({ allowedDomains: e.target.value })} placeholder="anka.com, anka.com.tr" helperText="Giriş ekranı, e-postası bu alanlarda olanlara kurumsal girişi gösterir." />

        <Box>
          <Typography variant="subtitle2" component="h3">Grup ve rol eşlemesi</Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 1.25 }}>Kişinin {entra ? "Entra" : "sağlayıcıdaki"} grubu burada varsa rolü her girişte buna göre ayarlanır.</Typography>
          <Stack spacing={1}>
            {f.groupRoleMap.map((r, i) => (
              <Stack key={i} direction="row" spacing={1} sx={{ alignItems: "center" }}>
                <TextField size="small" label={entra ? "Grup kimliği" : "Grup"} value={r.group} onChange={(e) => setMap(i, { group: e.target.value })} sx={{ flex: 2 }} />
                <TextField size="small" select label="Rol" value={r.role} onChange={(e) => setMap(i, { role: e.target.value })} sx={{ flex: 1, minWidth: 120 }}>{Object.entries(ROLE_LABEL).map(([k, l]) => <MenuItem key={k} value={k}>{l}</MenuItem>)}</TextField>
                <IconButton aria-label={`${i + 1}. eşlemeyi sil`} onClick={() => set({ groupRoleMap: f.groupRoleMap.filter((_, j) => j !== i) })}><DeleteIcon /></IconButton>
              </Stack>
            ))}
          </Stack>
          <Button size="small" startIcon={<AddIcon />} sx={{ mt: 1 }} onClick={() => set({ groupRoleMap: [...f.groupRoleMap, { group: "", role: "Employee" }] })}>Eşleme ekle</Button>
        </Box>

        <Stack>
          <FormControlLabel control={<Switch checked={f.enabled} onChange={(e) => set({ enabled: e.target.checked, required: e.target.checked && f.required })} />} label="Kurumsal girişi aç" />
          <FormControlLabel control={<Switch checked={f.autoProvision} onChange={(e) => set({ autoProvision: e.target.checked })} />} label="İlk girişte kullanıcıyı otomatik oluştur" />
          <FormControlLabel control={<Switch checked={f.required} disabled={!f.enabled} onChange={(e) => set({ required: e.target.checked })} />} label="Şifreyle girişi kapat" />
          {f.required && <Typography variant="body2" color="text.secondary">Adminler, sağlayıcıya ulaşılamadığında şirket dışarıda kalmasın diye şifreyle girmeye devam eder.</Typography>}
        </Stack>
        {save.error && <Alert severity="error">{errorMessage(save.error)}</Alert>}
        {saved && <Alert severity="success">Kaydedildi. Bağlantıyı test ederek doğrulayın.</Alert>}
        {test.error && <Alert severity="error">{errorMessage(test.error)}</Alert>}
        {test.data && (test.data.ok
          ? <Alert severity={test.data.secretReadable ? "success" : "warning"}>{test.data.secretReadable ? "Bağlantı çalışıyor." : "Sağlayıcıya ulaşıldı ama kayıtlı gizli anahtar okunamadı; yeniden yazın."} <Box component="span" sx={{ overflowWrap: "anywhere" }}>{test.data.issuer}</Box></Alert>
          : <Alert severity="error">{test.data.message}</Alert>)}
        <Stack direction="row" sx={{ gap: 1, flexWrap: "wrap" }}>
          <Button type="submit" variant="contained" disabled={!dirty || save.isPending}>Kaydet</Button>
          <Button variant="outlined" disabled={dirty || test.isPending || !q.data?.authority} onClick={() => test.mutate()}>{test.isPending ? "Deneniyor…" : "Bağlantıyı test et"}</Button>
          {dirty && q.data?.authority && <Typography variant="body2" color="text.secondary" sx={{ alignSelf: "center" }}>Test için önce kaydedin.</Typography>}
        </Stack>
      </Stack>
    </Section>
  );
}

interface Retention { auditRetentionDays: number; ticketRetentionDays: number | null; lastRunAt?: string | null }
const YEARS = [[90, "90 gün"], [180, "6 ay"], [365, "1 yıl"], [730, "2 yıl"], [1095, "3 yıl"], [1825, "5 yıl"], [3650, "10 yıl"]] as const;

export function RetentionCard() {
  const q = useQuery({ queryKey: ["retention"], queryFn: async () => (await api.get<Retention>("/api/privacy/retention")).data, refetchOnWindowFocus: false });
  const [f, setF] = useState<Retention | null>(null);
  const [ask, setAsk] = useState(false);
  useEffect(() => { if (q.data) setF(q.data); }, [q.data]);
  const save = useMutation({ mutationFn: async () => api.put("/api/privacy/retention", { auditRetentionDays: f!.auditRetentionDays, ticketRetentionDays: f!.ticketRetentionDays }), onSuccess: () => { setAsk(false); q.refetch(); } });
  if (q.error) return <ErrorState error={q.error} onRetry={() => q.refetch()} />;
  if (!f || !q.data) return <ListSkeleton rows={2} />;
  const options = (v: number | null) => (v && !YEARS.some(([d]) => d === v) ? [[v, `${v} gün`] as const, ...YEARS] : YEARS);
  const dirty = f.auditRetentionDays !== q.data.auditRetentionDays || f.ticketRetentionDays !== q.data.ticketRetentionDays;
  // Süre kısalıyorsa eski kayıtlar silinir: onay istenir
  const shorter = f.auditRetentionDays < q.data.auditRetentionDays || (f.ticketRetentionDays ?? Infinity) < (q.data.ticketRetentionDays ?? Infinity);
  return (
    <Section icon={<ClockIcon />} title="Saklama süreleri" hint="Süresi dolan kayıtlar her gece kalıcı olarak silinir.">
      <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
        <TextField select fullWidth label="Denetim kaydı" value={f.auditRetentionDays} onChange={(e) => setF({ ...f, auditRetentionDays: Number(e.target.value) })}>{options(f.auditRetentionDays).map(([d, l]) => <MenuItem key={d} value={d}>{l}</MenuItem>)}</TextField>
        <TextField select fullWidth label="Kapanmış talepler" value={f.ticketRetentionDays ?? 0} onChange={(e) => setF({ ...f, ticketRetentionDays: Number(e.target.value) || null })}><MenuItem value={0}>Süresiz sakla</MenuItem>{options(f.ticketRetentionDays).map(([d, l]) => <MenuItem key={d} value={d}>{l}</MenuItem>)}</TextField>
      </Stack>
      {save.error && <Alert severity="error" sx={{ mt: 2 }}>{errorMessage(save.error)}</Alert>}
      <Stack direction="row" spacing={2} sx={{ mt: 2, alignItems: "center" }}>
        <Button variant="contained" disabled={!dirty || save.isPending} onClick={() => (shorter ? setAsk(true) : save.mutate())}>Kaydet</Button>
        <Typography variant="body2" color="text.secondary">{q.data.lastRunAt ? `Son temizlik ${timeAgo(q.data.lastRunAt)}` : "Temizlik henüz çalışmadı."}</Typography>
      </Stack>
      <Dialog open={ask} onClose={() => setAsk(false)} maxWidth="xs">
        <DialogTitle>Saklama süresi kısalsın mı?</DialogTitle>
        <DialogContent><Typography variant="body2">Yeni süreyi aşan kayıtlar bu geceki temizlikte kalıcı olarak silinir ve geri getirilemez.</Typography></DialogContent>
        <DialogActions><Button onClick={() => setAsk(false)}>Vazgeç</Button><Button color="error" variant="contained" disabled={save.isPending} onClick={() => save.mutate()}>Süreyi kısalt</Button></DialogActions>
      </Dialog>
    </Section>
  );
}
