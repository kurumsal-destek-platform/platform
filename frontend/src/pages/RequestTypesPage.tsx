import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { DndContext, PointerSensor, closestCenter, useDraggable, useDroppable, useSensor, useSensors, type DragEndEvent } from "@dnd-kit/core";
import {
  Alert, Box, Button, Card, CardActionArea, Checkbox, Chip, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, IconButton, MenuItem, Paper, Stack, Switch,
  Tab, Tabs, TextField, ToggleButton, ToggleButtonGroup, Tooltip, Typography, useMediaQuery, useTheme,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import DeleteIcon from "@mui/icons-material/DeleteOutlined";
import DragIcon from "@mui/icons-material/DragIndicator";
import UpIcon from "@mui/icons-material/KeyboardArrowUp";
import DownIcon from "@mui/icons-material/KeyboardArrowDown";
import CloseIcon from "@mui/icons-material/Close";
import TypesIcon from "@mui/icons-material/DynamicFormOutlined";
import { useAuth } from "../auth";
import { api, CATEGORIES, errorMessage, isManagerRole, PRIORITIES, ROLE_LABEL, type ApprovalStep, type FieldType, type FormField, type RequestTypeT } from "../api";
import { cleanOptions, draftErrors, FIELD_TYPES, fieldKey, MAX_FIELDS, MAX_STEPS, move, STEP_KINDS, type Answers, type TypeDraft } from "../forms";
import DynamicForm from "../components/DynamicForm";
import PersonPicker from "../components/PersonPicker";
import { TYPE_ICONS, TypeIcon } from "../components/typeIcons";
import { EmptyState, ErrorState, ListSkeleton, PageHeader } from "../components/ui";

const EMPTY: TypeDraft = { name: "", description: "", icon: "help", category: "Diğer", priority: "Medium", fields: [], approvalSteps: [], active: true, sortOrder: 0 };

export default function RequestTypesPage() {
  const { user } = useAuth();
  const [edit, setEdit] = useState<{ id?: string; draft: TypeDraft } | null>(null);
  const q = useQuery({ queryKey: ["requestTypes", "all"], enabled: isManagerRole(user?.role), queryFn: async () => (await api.get<RequestTypeT[]>("/api/request-types", { params: { all: true } })).data });
  if (!isManagerRole(user?.role)) return <Alert severity="info">Talep türlerini yöneticiler düzenler.</Alert>;
  const create = () => setEdit({ draft: { ...EMPTY, sortOrder: Math.max(0, ...(q.data ?? []).map((t) => t.sortOrder)) + 1 } });
  return (
    <Box>
      <PageHeader title="Talep türleri" description="Çalışanların yeni talep açarken gördüğü seçenekler. Her türün kendi formu ve onay adımları olur."
        actions={<Button variant="contained" startIcon={<AddIcon />} onClick={create}>Yeni tür</Button>} />
      {q.isLoading && <ListSkeleton rows={4} height={96} />}
      <ErrorState error={q.error} onRetry={() => q.refetch()} />
      {q.data?.length === 0 && <EmptyState icon={<TypesIcon />} title="Henüz talep türü yok" body="İlk türü ekleyin; örneğin “Yazılım lisansı” ya da “Yeni donanım”." action={<Button variant="contained" onClick={create}>Yeni tür</Button>} />}
      <Box sx={{ display: "grid", gap: 2, gridTemplateColumns: { xs: "1fr", sm: "1fr 1fr", xl: "repeat(3, 1fr)" } }}>
        {q.data?.map((t) => (
          <Card key={t.id} sx={{ opacity: t.active ? 1 : 0.72 }}>
            <CardActionArea onClick={() => setEdit({ id: t.id, draft: t })} sx={{ p: 2, height: "100%", display: "flex", gap: 1.75, alignItems: "flex-start", justifyContent: "flex-start" }}>
              <Box sx={{ color: "primary.main", display: "flex", mt: 0.25 }}><TypeIcon name={t.icon} size={26} /></Box>
              <Box sx={{ minWidth: 0 }}>
                <Typography variant="subtitle1" component="h2">{t.name}{!t.active && <Chip size="small" label="Kapalı" sx={{ ml: 1 }} />}</Typography>
                <Typography variant="body2" color="text.secondary">{t.description}</Typography>
                <Typography variant="body2" sx={{ mt: 1 }}>
                  {t.fields.length ? `${t.fields.length} alan` : "Ek alan yok"}, {t.approvalSteps.length ? `${t.approvalSteps.length} onay adımı` : "onay gerekmiyor"}
                </Typography>
              </Box>
            </CardActionArea>
          </Card>
        ))}
      </Box>
      {edit && <Editor id={edit.id} initial={edit.draft} onClose={() => setEdit(null)} />}
    </Box>
  );
}

type FieldRow = FormField & { uid: number; saved: boolean };   // saved: kayıtlı alanın anahtarı değişmez (eski talepler bozulmasın)
type StepRow = ApprovalStep & { uid: number };
let uid = 1;

function Editor({ id, initial, onClose }: { id?: string; initial: TypeDraft; onClose: () => void }) {
  const qc = useQueryClient();
  const narrow = useMediaQuery(useTheme().breakpoints.down("md"));
  const [base, setBase] = useState({ ...initial, description: initial.description ?? "" });
  const [fields, setFields] = useState<FieldRow[]>(() => initial.fields.map((f) => ({ ...f, uid: uid++, saved: true })));
  const [steps, setSteps] = useState<StepRow[]>(() => initial.approvalSteps.map((s) => ({ ...s, uid: uid++ })));
  const [preview, setPreview] = useState<Answers>({});
  const [tab, setTab] = useState(0);
  const [tried, setTried] = useState(false);
  const [dirty, setDirty] = useState(false);
  const [ask, setAsk] = useState(false);
  const touch = <T,>(fn: (v: T) => void) => (v: T) => { setDirty(true); fn(v); };
  const set = touch((p: Partial<TypeDraft>) => setBase((b) => ({ ...b, ...p, description: p.description ?? b.description })));
  const putFields = touch(setFields as (f: FieldRow[]) => void), putSteps = touch(setSteps as (s: StepRow[]) => void);
  const sensors = useSensors(useSensor(PointerSensor, { activationConstraint: { distance: 4 } }));

  const draft: TypeDraft = {
    ...base, name: base.name.trim(), approvalSteps: steps.map(({ uid: _, ...s }) => s),
    fields: fields.map(({ uid: _, saved: _s, ...f }) => ({ ...f, label: f.label.trim(), options: f.type === "select" ? f.options : null })),
  };
  const errors = draftErrors(draft);
  const save = useMutation({
    mutationFn: async () => {
      const { name, description, icon, category, priority, active, sortOrder, approvalSteps } = draft;
      const body = { name, description, icon, category, priority, active, sortOrder, approvalSteps, fields: draft.fields.map((f) => ({ ...f, options: f.options && cleanOptions(f.options) })) };
      return id ? api.put(`/api/request-types/${id}`, body) : api.post("/api/request-types", body);
    },
    onSuccess: () => { qc.invalidateQueries({ queryKey: ["requestTypes"] }); onClose(); },
  });
  const submit = () => { setTried(true); if (!errors.length) save.mutate(); else setTab(0); };
  const close = () => (dirty ? setAsk(true) : onClose());

  const addField = (type: FieldType) => putFields([...fields, { uid: uid++, saved: false, key: fieldKey("", fields.map((f) => f.key)), label: "", type, required: false, options: type === "select" ? ["", ""] : null, help: null }]);
  const patchField = (i: number, p: Partial<FormField>) => putFields(fields.map((f, j) => {
    if (j !== i) return f;
    const next = { ...f, ...p };
    if (p.label !== undefined && !f.saved) next.key = fieldKey(p.label, fields.filter((_, k) => k !== i).map((x) => x.key));
    if (p.type === "select" && !f.options?.length) next.options = ["", ""];
    return next;
  }));
  const onDrag = (e: DragEndEvent) => {
    const from = fields.findIndex((f) => f.uid === e.active.id), to = fields.findIndex((f) => f.uid === e.over?.id);
    if (from >= 0 && to >= 0) putFields(move(fields, from, to));
  };

  const form = (
    <Stack spacing={3.5}>
      {tried && errors.length > 0 && <Alert severity="error"><Box component="ul" sx={{ m: 0, pl: 2 }}>{errors.map((e) => <li key={e}>{e}</li>)}</Box></Alert>}
      {save.error && <Alert severity="error">{errorMessage(save.error)}</Alert>}
      <Stack spacing={2}>
        <TextField label="Adı" value={base.name} onChange={(e) => set({ name: e.target.value })} required autoFocus={!id} placeholder="Yazılım lisansı" error={tried && base.name.trim().length < 2} slotProps={{ htmlInput: { maxLength: 80 } }} />
        <TextField label="Kısa açıklama" value={base.description} onChange={(e) => set({ description: e.target.value })} placeholder="Çalışan hangi durumda bunu seçmeli?" slotProps={{ htmlInput: { maxLength: 300 } }} />
        <Box>
          <Typography variant="body2" id="simge" sx={{ fontWeight: 600, mb: 0.75 }}>Simge</Typography>
          <ToggleButtonGroup exclusive value={base.icon} onChange={(_, v) => v && set({ icon: v })} aria-labelledby="simge" sx={{ flexWrap: "wrap", gap: 0.5 }}>
            {Object.entries(TYPE_ICONS).map(([k, { label }]) => <ToggleButton key={k} value={k} aria-label={label} title={label} sx={{ width: 42, height: 42, borderRadius: "10px !important", border: "1px solid !important", borderColor: "divider !important", m: "0 !important" }}><TypeIcon name={k} /></ToggleButton>)}
          </ToggleButtonGroup>
        </Box>
        <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
          <TextField select fullWidth label="Kategori" value={base.category} onChange={(e) => set({ category: e.target.value })}>{CATEGORIES.map((c) => <MenuItem key={c} value={c}>{c}</MenuItem>)}</TextField>
          <TextField select fullWidth label="Varsayılan öncelik" value={base.priority} onChange={(e) => set({ priority: e.target.value })}>{Object.entries(PRIORITIES).map(([k, l]) => <MenuItem key={k} value={k}>{l}</MenuItem>)}</TextField>
        </Stack>
        <FormControlLabel control={<Switch checked={base.active} onChange={(e) => set({ active: e.target.checked })} />} label="Çalışanlar bu türü görebilir" />
      </Stack>

      <Box component="section">
        <Typography variant="subtitle1" component="h3">Form alanları</Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 1.5 }}>Başlık ve açıklama her formda zaten vardır. Tutup sürükleyerek ya da okları kullanarak sıralayın.</Typography>
        <DndContext sensors={sensors} collisionDetection={closestCenter} onDragEnd={onDrag}>
          <Stack spacing={1.25}>
            {fields.map((f, i) => <FieldEditor key={f.uid} f={f} i={i} count={fields.length} tried={tried} onChange={(p) => patchField(i, p)} onMove={(d) => putFields(move(fields, i, i + d))} onRemove={() => putFields(fields.filter((_, j) => j !== i))} />)}
          </Stack>
        </DndContext>
        <Stack direction="row" role="group" aria-label="Alan ekle" sx={{ mt: 1.5, flexWrap: "wrap", gap: 0.75 }}>
          {Object.entries(FIELD_TYPES).map(([k, l]) => <Button key={k} size="small" variant="outlined" startIcon={<AddIcon />} disabled={fields.length >= MAX_FIELDS} onClick={() => addField(k as FieldType)}>{l}</Button>)}
        </Stack>
      </Box>

      <Box component="section">
        <Typography variant="subtitle1" component="h3">Onay adımları</Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 1.5 }}>{steps.length ? "Adımlar sırayla işler; biri reddederse talep kapanır." : "Onay adımı yoksa talep doğrudan destek ekibine gider."}</Typography>
        <Stack component="ol" spacing={1.25} sx={{ m: 0, p: 0, listStyle: "none" }}>
          {steps.map((s, i) => {
            const patch = (p: Partial<ApprovalStep>) => putSteps(steps.map((x, j) => (j === i ? { ...x, ...p } : x)));
            return (
              <Paper key={s.uid} component="li" variant="outlined" sx={{ p: 1.5, borderRadius: 2.5 }}>
                <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1.25 }}>
                  <Typography variant="body2" sx={{ fontWeight: 700, flex: 1 }}>{i + 1}. adım</Typography>
                  <MoveButtons name={`${i + 1}. adım`} first={i === 0} last={i === steps.length - 1} onMove={(d) => putSteps(move(steps, i, i + d))} />
                  <IconButton size="small" aria-label={`${i + 1}. adımı sil`} onClick={() => putSteps(steps.filter((_, j) => j !== i))}><DeleteIcon fontSize="small" /></IconButton>
                </Stack>
                <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5}>
                  <TextField select size="small" fullWidth label="Kim onaylar" value={s.kind} onChange={(e) => { const kind = e.target.value as ApprovalStep["kind"]; patch({ kind, userId: null, role: kind === "role" ? "Manager" : null, label: null }); }}>
                    {Object.entries(STEP_KINDS).map(([k, l]) => <MenuItem key={k} value={k}>{l}</MenuItem>)}
                  </TextField>
                  {s.kind === "role" && <TextField select size="small" fullWidth label="Rol" value={s.role ?? "Manager"} onChange={(e) => patch({ role: e.target.value, label: null })}>{["Manager", "Admin", "Agent"].map((r) => <MenuItem key={r} value={r}>{ROLE_LABEL[r]}</MenuItem>)}</TextField>}
                  {s.kind === "user" && <Box sx={{ width: "100%" }}><PersonPicker size="small" label="Kişi" required value={s.userId ?? ""} error={tried && !s.userId} initialName={s.label?.replace(/ onayı$/, "")} onChange={(uidNew, u) => patch({ userId: uidNew || null, label: u ? `${u.fullName} onayı` : null })} /></Box>}
                </Stack>
              </Paper>
            );
          })}
        </Stack>
        <Button sx={{ mt: 1.25 }} size="small" variant="outlined" startIcon={<AddIcon />} disabled={steps.length >= MAX_STEPS} onClick={() => putSteps([...steps, { uid: uid++, kind: "department_manager" }])}>Onay adımı ekle</Button>
      </Box>
    </Stack>
  );

  const previewPane = (
    <Box>
      <Stack direction="row" spacing={1.5} sx={{ alignItems: "center", mb: 2 }}>
        <Box sx={{ color: "primary.main", display: "flex" }}><TypeIcon name={base.icon} size={28} /></Box>
        <Box><Typography variant="h6" component="h3">{base.name || "Adsız tür"}</Typography><Typography variant="body2" color="text.secondary">{base.description}</Typography></Box>
      </Stack>
      <Stack spacing={2}>
        <TextField label="Kısa başlık" disabled required />
        <DynamicForm fields={draft.fields.map((f) => ({ ...f, options: f.options && cleanOptions(f.options) }))} values={preview} onChange={setPreview} />
        <TextField label="Açıklama" disabled multiline minRows={2} />
      </Stack>
    </Box>
  );

  return (
    <Dialog open onClose={close} fullWidth maxWidth="lg" fullScreen={narrow} aria-labelledby="tur-baslik">
      <DialogTitle id="tur-baslik" sx={{ display: "flex", alignItems: "center" }}>
        <Box component="span" sx={{ flex: 1 }}>{id ? "Talep türünü düzenle" : "Yeni talep türü"}</Box>
        <IconButton aria-label="Kapat" onClick={close}><CloseIcon /></IconButton>
      </DialogTitle>
      {narrow && <Tabs value={tab} onChange={(_, v) => setTab(v)} sx={{ px: 2, borderBottom: 1, borderColor: "divider" }}><Tab label="Düzenle" /><Tab label="Önizleme" /></Tabs>}
      <DialogContent dividers={!narrow} sx={{ p: 0, display: "grid", gridTemplateColumns: { xs: "1fr", md: "minmax(0, 1.35fr) minmax(0, 1fr)" } }}>
        {(!narrow || tab === 0) && <Box sx={{ p: { xs: 2, sm: 3 } }}>{form}</Box>}
        {(!narrow || tab === 1) && (
          <Box sx={{ p: { xs: 2, sm: 3 }, bgcolor: "background.default", borderLeft: { md: 1 }, borderColor: { md: "divider" } }}>
            {!narrow && <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>Çalışanın göreceği form</Typography>}
            {previewPane}
          </Box>
        )}
      </DialogContent>
      <DialogActions sx={{ px: 3, py: 1.5 }}>
        <Button onClick={close}>Vazgeç</Button>
        <Button variant="contained" disabled={save.isPending} onClick={submit}>{save.isPending ? "Kaydediliyor…" : "Kaydet"}</Button>
      </DialogActions>
      <Dialog open={ask} onClose={() => setAsk(false)} maxWidth="xs">
        <DialogTitle>Değişiklikler kaydedilmedi</DialogTitle>
        <DialogContent><Typography variant="body2">Kapatırsanız yaptığınız değişiklikler kaybolur.</Typography></DialogContent>
        <DialogActions><Button onClick={() => setAsk(false)}>Düzenlemeye dön</Button><Button color="error" onClick={onClose}>Kaydetmeden kapat</Button></DialogActions>
      </Dialog>
    </Dialog>
  );
}

function MoveButtons({ name, first, last, onMove }: { name: string; first: boolean; last: boolean; onMove: (d: number) => void }) {
  return (<>
    <IconButton size="small" aria-label={`${name}: yukarı taşı`} disabled={first} onClick={() => onMove(-1)}><UpIcon fontSize="small" /></IconButton>
    <IconButton size="small" aria-label={`${name}: aşağı taşı`} disabled={last} onClick={() => onMove(1)}><DownIcon fontSize="small" /></IconButton>
  </>);
}

function FieldEditor({ f, i, count, tried, onChange, onMove, onRemove }: {
  f: FieldRow; i: number; count: number; tried: boolean; onChange: (p: Partial<FormField>) => void; onMove: (d: number) => void; onRemove: () => void;
}) {
  const drag = useDraggable({ id: f.uid });
  const drop = useDroppable({ id: f.uid });
  const name = f.label || `${i + 1}. alan`;
  return (
    <Paper ref={(el: HTMLDivElement | null) => { drag.setNodeRef(el); drop.setNodeRef(el); }} variant="outlined"
      sx={{ p: 1.5, borderRadius: 2.5, position: "relative", zIndex: drag.isDragging ? 5 : "auto", boxShadow: drag.isDragging ? 6 : 0,
        borderColor: drop.isOver && !drag.isDragging ? "primary.main" : "divider", transform: drag.transform ? `translate(0, ${drag.transform.y}px)` : undefined }}>
      <Stack direction="row" spacing={0.5} sx={{ alignItems: "center", mb: 1.25 }}>
        <Tooltip title="Sürükleyip taşı"><Box {...drag.listeners} aria-hidden sx={{ display: "flex", cursor: "grab", color: "text.secondary", touchAction: "none", p: 0.5 }}><DragIcon fontSize="small" /></Box></Tooltip>
        <Typography variant="body2" noWrap sx={{ fontWeight: 700, flex: 1 }}>{name}</Typography>
        <MoveButtons name={name} first={i === 0} last={i === count - 1} onMove={onMove} />
        <IconButton size="small" aria-label={`${name}: sil`} onClick={onRemove}><DeleteIcon fontSize="small" /></IconButton>
      </Stack>
      <Stack spacing={1.5}>
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5}>
          <TextField size="small" label="Alan adı" value={f.label} autoFocus={!f.saved && !f.label} required error={tried && !f.label.trim()} onChange={(e) => onChange({ label: e.target.value })} sx={{ flex: 2 }} slotProps={{ htmlInput: { maxLength: 120 } }} />
          <TextField size="small" select label="Türü" value={f.type} onChange={(e) => onChange({ type: e.target.value as FieldType })} sx={{ flex: 1, minWidth: 150 }}>{Object.entries(FIELD_TYPES).map(([k, l]) => <MenuItem key={k} value={k}>{l}</MenuItem>)}</TextField>
        </Stack>
        {f.type === "select" && <TextField size="small" label="Seçenekler" multiline minRows={2} value={(f.options ?? []).join("\n")} onChange={(e) => onChange({ options: e.target.value.split("\n") })} helperText="Her satıra bir seçenek yazın." error={tried && cleanOptions(f.options).length < 2} />}
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5} sx={{ alignItems: { sm: "center" } }}>
          <TextField size="small" label="Yardım metni (isteğe bağlı)" value={f.help ?? ""} onChange={(e) => onChange({ help: e.target.value || null })} sx={{ flex: 1 }} />
          <FormControlLabel control={<Checkbox size="small" checked={f.required} onChange={(e) => onChange({ required: e.target.checked })} />} label="Zorunlu" />
        </Stack>
      </Stack>
    </Paper>
  );
}
