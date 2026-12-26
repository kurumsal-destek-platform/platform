import { Checkbox, FormControl, FormControlLabel, FormHelperText, MenuItem, Stack, TextField } from "@mui/material";
import type { FormField } from "../api";
import type { Answers } from "../forms";
import PersonPicker from "./PersonPicker";

export const fieldId = (key: string) => `alan-${key}`;

// Yöneticinin tanımladığı şemadan formu çizer. Yeni talep ekranı ve düzenleyicideki önizleme aynı bileşeni kullanır.
export default function DynamicForm({ fields, values, onChange, errors = {} }: {
  fields: FormField[]; values: Answers; onChange: (v: Answers) => void; errors?: Record<string, string>;
}) {
  const set = (key: string, v: string) => onChange({ ...values, [key]: v });
  return (
    <Stack spacing={2}>
      {fields.map((f) => {
        const v = values[f.key] ?? "";
        const err = errors[f.key];
        const common = { id: fieldId(f.key), label: f.label || "Adsız alan", required: f.required, error: !!err, helperText: err ?? f.help ?? undefined };
        switch (f.type) {
          case "checkbox":
            return (
              <FormControl key={f.key} error={!!err} required={f.required}>
                <FormControlLabel label={f.label || "Adsız alan"} control={<Checkbox id={common.id} checked={v === "true"} onChange={(e) => set(f.key, e.target.checked ? "true" : "")} />} />
                {common.helperText && <FormHelperText sx={{ mt: 0 }}>{common.helperText}</FormHelperText>}
              </FormControl>
            );
          case "user":
            return <PersonPicker key={f.key} {...common} value={v} onChange={(id) => set(f.key, id)} />;
          case "select":
            return (
              <TextField key={f.key} {...common} select value={v} onChange={(e) => set(f.key, e.target.value)}>
                {!f.required && <MenuItem value=""><em>Seçilmedi</em></MenuItem>}
                {(f.options ?? []).filter(Boolean).map((o) => <MenuItem key={o} value={o}>{o}</MenuItem>)}
              </TextField>
            );
          case "textarea":
            return <TextField key={f.key} {...common} multiline minRows={3} value={v} onChange={(e) => set(f.key, e.target.value)} />;
          case "number":
            return <TextField key={f.key} {...common} value={v} onChange={(e) => set(f.key, e.target.value.replace(/[^\d.,-]/g, ""))} slotProps={{ htmlInput: { inputMode: "decimal" } }} />;
          case "date":
            return <TextField key={f.key} {...common} type="date" value={v} onChange={(e) => set(f.key, e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />;
          default:
            return <TextField key={f.key} {...common} value={v} onChange={(e) => set(f.key, e.target.value)} />;
        }
      })}
    </Stack>
  );
}
