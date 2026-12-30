export interface SsoDiscover { sso: boolean; required: boolean; provider: string }

const SSO_ERRORS: Record<string, string> = {
  not_configured: "Bu e-posta adresi için kurumsal giriş kurulmamış. Şifrenizle giriş yapın.",
  provider_unreachable: "Kimlik sağlayıcıya ulaşılamadı. Birazdan tekrar deneyin.",
  provider_error: "Kimlik sağlayıcı girişi tamamlayamadı. Tekrar deneyin; sürerse BT ekibinize bildirin.",
  cancelled: "Kurumsal giriş iptal edildi.",
  state: "Giriş isteğinin süresi doldu. Baştan deneyin.",
  token: "Kimlik sağlayıcıdan giriş bilgisi alınamadı. BT ekibiniz istemci anahtarını kontrol etmeli.",
  signature: "Kimlik sağlayıcının yanıtı doğrulanamadı. BT ekibinize bildirin.",
  nonce: "Giriş isteği eşleşmedi. Baştan deneyin.",
  claims: "Kurumsal hesabınızda e-posta bilgisi yok. BT ekibinize bildirin.",
  domain: "Bu hesabın e-posta alanı şirketinizin izin verilen alanları arasında değil.",
  not_invited: "Kurumsal hesabınız doğru ama ESENN'de kullanıcınız yok. Yöneticinizden davet isteyin.",
  inactive: "Hesabınız devre dışı. Yöneticinize başvurun.",
};
export const ssoErrorText = (code: string | null) => (!code ? "" : SSO_ERRORS[code] ?? "Kurumsal giriş tamamlanamadı. Tekrar deneyin.");

// Entra ID yetkili adresi kiracı kimliğinden kurulur
const ENTRA = "https://login.microsoftonline.com/";
export const entraAuthority = (tenant: string) => (tenant.trim() ? `${ENTRA}${tenant.trim().replace(/\/v2\.0$/, "")}/v2.0` : "");
export const entraTenant = (authority: string) => (authority.startsWith(ENTRA) ? authority.slice(ENTRA.length).replace(/\/v2\.0\/?$/, "") : authority);

export const splitDomains = (s: string) => [...new Set(s.split(/[\s,;]+/).map((d) => d.trim().toLowerCase().replace(/^@/, "")).filter(Boolean))];

// ---- Okul / kişisel Microsoft hesabıyla giriş ve grup çalışma alanı (docs/CALISMA-ALANI.md)
export interface MsStatus { enabled: boolean; allowNewWorkspaces: boolean; demo?: boolean }
export type MsIntent = "login" | "create" | "join";

const MS_ERRORS: Record<string, string> = {
  not_configured: "Okul/kişisel Microsoft girişi bu sunucuda kurulmamış.",
  provider_unreachable: "Microsoft'a ulaşılamadı. Birazdan tekrar deneyin.",
  provider_error: "Microsoft girişi tamamlayamadı. Tekrar deneyin.",
  cancelled: "Microsoft ile giriş iptal edildi.",
  state: "Giriş isteğinin süresi doldu. Baştan deneyin.",
  token: "Microsoft'tan giriş bilgisi alınamadı. Tekrar deneyin.",
  signature: "Microsoft'un yanıtı doğrulanamadı.",
  nonce: "Giriş isteği eşleşmedi. Baştan deneyin.",
  claims: "Microsoft hesabınızda e-posta bilgisi yok.",
  no_account: "Bu Microsoft hesabıyla henüz bir çalışma alanın yok. Yeni bir tane aç ya da arkadaşının koduyla katıl.",
  bad_code: "Katılma kodu geçersiz ya da süresi dolmuş. Kodu çalışma alanı yöneticisinden tekrar iste.",
  already_member: "Bu hesap zaten bir çalışma alanına üye. Giriş yapıp oradan devam et.",
  company_account: "Bu e-posta bir şirket hesabına ait. Şirketinin girişini (e-posta ve şifre ya da kurumsal giriş) kullan.",
  email_unverified: "Bu e-postayla açılmış bir hesap var ama okulunun Microsoft hesabı e-postayı doğrulanmış göstermiyor. Önceki giriş yönteminle gir.",
  other_microsoft_account: "Bu hesap başka bir Microsoft hesabına bağlı. O hesapla gir.",
  workspaces_closed: "Bu sunucuda yeni çalışma alanı açılamıyor; bir arkadaşının koduyla katılabilirsin.",
  inactive: "Hesabın devre dışı. Çalışma alanı yöneticisine başvur.",
  intent: "Geçersiz istek.",
};
export const msErrorText = (code: string | null) => (!code ? "" : MS_ERRORS[code] ?? "Microsoft ile giriş tamamlanamadı. Tekrar deneyin.");

export function msStartUrl(intent: MsIntent, opts: { workspace?: string; code?: string; remember?: boolean } = {}): string {
  const q = new URLSearchParams({ intent });
  if (intent === "create" && opts.workspace?.trim()) q.set("workspace", opts.workspace.trim());
  if (intent === "join" && opts.code) q.set("code", opts.code.trim());
  if (opts.remember) q.set("remember", "true");
  return `/api/auth/microsoft/start?${q.toString()}`;
}

// Katılma kodu: ESN-XXXX-XXXX. Yazarken tire ve büyük harf otomatik; karışan harfler (O→0, I/L→1) düzeltilir.
const CODE_ALPHABET = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
export function normalizeJoinCode(input: string): string | null {
  let c = input.toUpperCase().replace(/[^A-Z0-9]/g, "").replace(/O/g, "0").replace(/[IL]/g, "1");
  if (c.startsWith("ESN")) c = c.slice(3);
  return c.length === 8 && [...c].every((ch) => CODE_ALPHABET.includes(ch)) ? `ESN-${c.slice(0, 4)}-${c.slice(4)}` : null;
}

// Deneme modu (sadece geliştirme ortamı): Microsoft yerine seçilen deneme hesabıyla dönüş
export type MsDemoKind = "school" | "personal" | "school_unverified";
export function msDemoUrl(state: string, email: string, name: string, kind: MsDemoKind): string {
  const q = new URLSearchParams({ state, email, kind });
  if (name) q.set("name", name);
  return `/api/auth/microsoft/demo-callback?${q.toString()}`;
}
