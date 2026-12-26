import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Autocomplete, Avatar, Box, TextField, Typography } from "@mui/material";
import { api, roleLine, type DirectoryUser } from "../api";
import { avatarColor } from "../theme";
import { initials } from "../people";

// Firmadaki kişilerden arayarak seçim. Değer kullanıcı kimliğidir; ad ekranda kalır.
export default function PersonPicker({ id, label, value, onChange, required, error, helperText, initialName, filter, size }: {
  id?: string; label: string; value: string; onChange: (id: string, user: DirectoryUser | null) => void; required?: boolean; error?: boolean; helperText?: string;
  initialName?: string | null; filter?: (u: DirectoryUser) => boolean; size?: "small" | "medium";
}) {
  const [text, setText] = useState("");
  const [q, setQ] = useState("");
  const [picked, setPicked] = useState<DirectoryUser | null>(value ? { id: value, fullName: initialName ?? "Seçili kişi", role: "" } : null);
  useEffect(() => { const t = setTimeout(() => setQ(text === picked?.fullName ? "" : text.trim()), 200); return () => clearTimeout(t); }, [text, picked]);
  useEffect(() => { if (!value) setPicked(null); }, [value]);
  // Kayıtlı kişinin adı bilinmiyorsa dizinden bul
  const dir = useQuery({
    queryKey: ["directory", q, 20], staleTime: 60_000,
    queryFn: async () => (await api.get<DirectoryUser[]>("/api/people/directory", { params: { q, limit: 20 } })).data,
  });
  const known = picked?.role === "" ? dir.data?.find((u) => u.id === picked.id) : undefined;
  useEffect(() => { if (known) setPicked(known); }, [known]);

  return (
    <Autocomplete id={id} size={size} options={(dir.data ?? []).filter(filter ?? (() => true))} value={picked} loading={dir.isLoading}
      filterOptions={(x) => x} isOptionEqualToValue={(a, b) => a.id === b.id} getOptionLabel={(u) => u.fullName}
      onInputChange={(_, v) => setText(v)} onChange={(_, u) => { setPicked(u); onChange(u?.id ?? "", u); }}
      noOptionsText="Bu ada uyan kişi yok" loadingText="Aranıyor…" clearText="Temizle" openText="Kişileri göster" closeText="Kapat"
      renderOption={({ key, ...p }, u) => (
        <Box component="li" key={key} {...p} sx={{ gap: 1.25 }}>
          <Avatar sx={{ width: 28, height: 28, fontSize: 11, fontWeight: 700, color: "#fff", bgcolor: avatarColor(u.fullName) }}>{initials(u.fullName)}</Avatar>
          <Box><Typography variant="body2">{u.fullName}</Typography><Typography variant="caption" color="text.secondary">{roleLine(u.role, u.department)}</Typography></Box>
        </Box>
      )}
      renderInput={(p) => <TextField {...p} label={label} required={required} error={error} helperText={helperText} placeholder="Ad yazarak arayın" />} />
  );
}
