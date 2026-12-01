import { describe, expect, it } from "vitest";
import { getContrastRatio } from "@mui/material";
import { DEFAULT_COLOR, PRESETS, isValidThemeColor, resolveColors } from "../theme";

describe("Kullanıcı temaları", () => {
  it("varsayılan ESENN renkleri değişmedi", () => {
    expect(DEFAULT_COLOR).toBe("esenn");
    expect(resolveColors("esenn", false).primary).toBe("#1d6b63");
    expect(resolveColors("esenn", false).sidebar).toBe("#17302d");
  });
  it("geçersiz renk varsayılana düşer", () => {
    expect(isValidThemeColor("javascript:alert(1)")).toBe(false);
    expect(resolveColors("yok-boyle-tema", false)).toEqual(resolveColors("esenn", false));
  });
  it("her tema ve özel renk okunabilir (WCAG 4.5:1)", () => {
    for (const c of [...PRESETS.map((p) => p.id), "#ffee00", "#00ffcc", "#101010"]) {
      const light = resolveColors(c, false);
      expect(getContrastRatio(light.primary, "#ffffff")).toBeGreaterThanOrEqual(4.5);
      const dark = resolveColors(c, true);
      expect(getContrastRatio(dark.primary, dark.bg)).toBeGreaterThanOrEqual(4.5);
    }
  });
});
