const isMac = typeof navigator !== "undefined" && /Mac|iPhone|iPad/.test(navigator.userAgent);
export const shortcutLabel = isMac ? "⌘K" : "Ctrl K";
