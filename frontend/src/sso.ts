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
