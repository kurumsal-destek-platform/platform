import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Divider, Stack, Tab, Tabs, TextField, Typography,
} from "@mui/material";
import SchoolIcon from "@mui/icons-material/SchoolOutlined";
import { api } from "../api";
import { msStartUrl, normalizeJoinCode, type MsIntent, type MsStatus } from "../sso";

// Giriş sayfası: okul / kişisel Microsoft hesabıyla giriş, grup çalışma alanı açma ya da koda katılma.
// Sunucuda kurulmadıysa hiç görünmez.
export default function SchoolSignIn({ remember, openChooser, onChooserClosed }: {
  remember: boolean; openChooser?: boolean; onChooserClosed?: () => void;
}) {
  const status = useQuery({
    queryKey: ["msStatus"],
    queryFn: async () => (await api.get<MsStatus>("/api/auth/microsoft/status")).data,
    staleTime: 5 * 60_000, retry: false,
  });
  const [chooser, setChooser] = useState(false);
  if (!status.data?.enabled) return null;
  const go = (intent: MsIntent, opts: { workspace?: string; code?: string } = {}) => {
    window.location.href = msStartUrl(intent, { ...opts, remember });
  };
  const open = chooser || !!openChooser;
  return (
    <>
      <Divider><Typography variant="caption" color="text.secondary">Okul ya da kişisel hesap{status.data.demo ? " · deneme modu" : ""}</Typography></Divider>
      <Button variant="outlined" size="large" startIcon={<SchoolIcon />} onClick={() => go("login")}>
        Okul / kişisel Microsoft hesabıyla gir
      </Button>
      <Typography variant="body2" sx={{ textAlign: "center" }}>
        Grup ödevi mi? <Button size="small" onClick={() => setChooser(true)}>Çalışma alanı aç ya da koda katıl</Button>
      </Typography>
      {open && (
        <WorkspaceChooser allowCreate={status.data.allowNewWorkspaces} onGo={go}
          onClose={() => { setChooser(false); onChooserClosed?.(); }} />
      )}
    </>
  );
}

function WorkspaceChooser({ allowCreate, onGo, onClose }: {
  allowCreate: boolean; onGo: (i: MsIntent, o: { workspace?: string; code?: string }) => void; onClose: () => void;
}) {
  const [tab, setTab] = useState(allowCreate ? 0 : 1);
  const [name, setName] = useState("");
  const [code, setCode] = useState("");
  const norm = normalizeJoinCode(code);
  return (
    <Dialog open onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>Grup çalışma alanı</DialogTitle>
      <DialogContent>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          Şirket gerekmez: okul ya da kişisel (outlook.com, hotmail) Microsoft hesabınla gir. Her ödev ayrı bir proje olur; projeyi
          sadece üyeleri görür.
        </Typography>
        <Tabs value={tab} onChange={(_, v) => setTab(v)} variant="fullWidth" sx={{ mb: 2 }}>
          <Tab label="Yeni aç" disabled={!allowCreate} />
          <Tab label="Koda katıl" />
        </Tabs>
        {tab === 0 ? (
          <Stack spacing={1}>
            <TextField autoFocus label="Çalışma alanı adı" placeholder="ör. Yazılım Mühendisliği – 3. grup" value={name}
              onChange={(e) => setName(e.target.value)} slotProps={{ htmlInput: { maxLength: 80 } }} />
            <Typography variant="caption" color="text.secondary">Açan kişi yönetici olur ve arkadaşları için katılma kodu üretir.</Typography>
          </Stack>
        ) : (
          <Box>
            <TextField autoFocus fullWidth label="Katılma kodu" placeholder="ESN-7K2Q-9MXD" value={code}
              onChange={(e) => setCode(e.target.value)} error={!!code && !norm}
              helperText={code && !norm ? "Kod ESN-XXXX-XXXX biçiminde olmalı" : "Kodu çalışma alanını açan arkadaşından al"} />
          </Box>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Vazgeç</Button>
        {tab === 0
          ? <Button variant="contained" disabled={name.trim().length < 2} onClick={() => onGo("create", { workspace: name })}>Microsoft ile aç</Button>
          : <Button variant="contained" disabled={!norm} onClick={() => onGo("join", { code: norm! })}>Microsoft ile katıl</Button>}
      </DialogActions>
    </Dialog>
  );
}
