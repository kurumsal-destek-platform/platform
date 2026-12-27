export const initials = (name?: string | null) =>
  (name ?? "?").trim().split(/\s+/).map((p) => p[0] ?? "").slice(0, 2).join("").toLocaleUpperCase("tr-TR");
