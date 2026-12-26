import type { ApprovalStep, FieldType, FormField, RequestTypeT } from "./api";

// ---- Talep formu: sunucudaki şemanın ekrandaki kuralları (RequestForms.cs ile aynı) ----
export const MAX_FIELDS = 20, MAX_STEPS = 5, MAX_VALUE = 2000;

export const FIELD_TYPES: Record<FieldType, string> = {
  text: "Kısa metin", textarea: "Uzun metin", select: "Seçim listesi", date: "Tarih", number: "Sayı", checkbox: "Onay kutusu", user: "Kişi seçici",
};
export const STEP_KINDS: Record<ApprovalStep["kind"], string> = { department_manager: "Departman yöneticisi", role: "Bir rol", user: "Belirli kişi" };

export type Answers = Record<string, string>;

export function validateAnswers(fields: FormField[], a: Answers): Record<string, string> {
  const errors: Record<string, string> = {};
  for (const f of fields) {
    const v = (a[f.key] ?? "").trim();
    if (f.type === "checkbox") { if (f.required && v !== "true") errors[f.key] = "Devam etmek için işaretleyin."; continue; }
    if (!v) { if (f.required) errors[f.key] = "Bu alan gerekli."; continue; }
    if (v.length > MAX_VALUE) errors[f.key] = `En fazla ${MAX_VALUE} karakter yazabilirsiniz.`;
    else if (f.type === "number" && !Number.isFinite(Number(v.replace(",", ".")))) errors[f.key] = "Sayı yazın.";
    else if (f.type === "date" && !/^\d{4}-\d{2}-\d{2}$/.test(v)) errors[f.key] = "Tarih seçin.";
    else if (f.type === "select" && !f.options?.includes(v)) errors[f.key] = "Listeden seçin.";
  }
  return errors;
}

// Sunucuya sadece dolu cevaplar gider
export function toPayload(fields: FormField[], a: Answers): Answers {
  const out: Answers = {};
  for (const f of fields) {
    const v = (a[f.key] ?? "").trim();
    if (v && !(f.type === "checkbox" && v !== "true")) out[f.key] = f.type === "number" ? v.replace(",", ".") : v;
  }
  return out;
}

// "Lisans adı" → "lisans_adi"; çakışırsa sonuna sayı eklenir
export function fieldKey(label: string, taken: string[]): string {
  const map: Record<string, string> = { ç: "c", ğ: "g", ı: "i", ö: "o", ş: "s", ü: "u" };
  let base = label.toLocaleLowerCase("tr-TR").replace(/[çğıöşü]/g, (c) => map[c]).normalize("NFD").replace(/[\u0300-\u036f]/g, "")
    .replace(/[^a-z0-9]+/g, "_").replace(/^_+|_+$/g, "").slice(0, 34);
  if (!/^[a-z]/.test(base)) base = `alan${base ? `_${base}` : ""}`;
  let key = base;
  for (let i = 2; taken.includes(key); i++) key = `${base}_${i}`;
  return key;
}

export type TypeDraft = Pick<RequestTypeT, "name" | "description" | "icon" | "category" | "priority" | "fields" | "approvalSteps" | "active" | "sortOrder">;

export function draftErrors(d: TypeDraft): string[] {
  const e: string[] = [];
  if (d.name.trim().length < 2) e.push("Talep türüne bir ad verin.");
  if (d.name.length > 80) e.push("Ad en fazla 80 karakter olabilir.");
  if (d.fields.length > MAX_FIELDS) e.push(`En fazla ${MAX_FIELDS} alan eklenebilir.`);
  d.fields.forEach((f, i) => {
    if (!f.label.trim()) e.push(`${i + 1}. alanın adı boş.`);
    if (f.type === "select") {
      const o = cleanOptions(f.options);
      if (o.length < 2) e.push(`“${f.label || `${i + 1}. alan`}” için en az iki farklı seçenek yazın.`);
      if (o.length > 30) e.push(`“${f.label}” için en fazla 30 seçenek olabilir.`);
    }
  });
  d.approvalSteps.forEach((s, i) => { if (s.kind === "user" && !s.userId) e.push(`${i + 1}. onay adımında kişi seçin.`); });
  return e;
}

export const cleanOptions = (o?: string[] | null) => [...new Set((o ?? []).map((x) => x.trim()).filter(Boolean))];

export function move<T>(list: T[], from: number, to: number): T[] {
  if (to < 0 || to >= list.length || from === to) return list;
  const next = [...list];
  next.splice(to, 0, ...next.splice(from, 1));
  return next;
}
