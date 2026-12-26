// Tanıtım turu bir kez gösterilir. Sürüm artınca (yeni özellikler) herkes bir kez daha görür.
const key = (id: string) => `kdp_tour2_${id}`;
export const tourSeen = (id: string) => { try { return localStorage.getItem(key(id)) === "1"; } catch { return true; } };
export const markTour = (id: string) => { try { localStorage.setItem(key(id), "1"); } catch { /* yok say */ } };
export const resetTour = (id: string) => { try { localStorage.removeItem(key(id)); } catch { /* yok say */ } };
