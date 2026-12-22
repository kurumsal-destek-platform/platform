# Microsoft ile giriş (Entra ID / OpenID Connect)

**Ne çözer:** Çalışanlar şirket hesabıyla girer, ayrı şifre yok. Biri işten ayrılınca BT ekibi hesabını Microsoft'ta kapatır, ESENN'e erişimi de o an biter. Şirketin Microsoft'taki MFA ve koşullu erişim kuralları ESENN için de geçerli olur.

**Nasıl:** Standart OpenID Connect "authorization code + PKCE" akışı. Entra ID için yazıldı; Keycloak, Google Workspace gibi OIDC sağlayıcılarla da çalışır (Sağlayıcı: `oidc`).

## Akış

1. Giriş ekranı e-postayı alır, `GET /api/auth/sso/discover?email=` ile alan adının kurumsal girişi var mı bakar.
2. Varsa "Microsoft ile giriş yap" → `GET /api/auth/sso/start?email=&remember=` → Microsoft'un giriş sayfası.
3. Dönüş `GET /api/auth/sso/callback`: durum çerezi (tarayıcı bu girişi kendisi mi başlattı), PKCE, `id_token` imzası, yayıncı, hedef (client id), süre ve nonce doğrulanır.
4. Hesap eşleşir: önce Microsoft'taki değişmez kimlik (`oid`), yoksa e-posta. Hesap yoksa ve "otomatik oluştur" açıksa Çalışan olarak açılır.
5. Çerezli oturum açılır, arayüz `/sso/complete` adresine döner (frontend: `GET /api/auth/me` ile devam). Hata olursa `/login?sso_error=<kod>`.

| `sso_error` | Anlamı |
|---|---|
| `not_configured` | Bu alan adı için kurumsal giriş yok |
| `provider_unreachable` | Microsoft'a ulaşılamadı |
| `cancelled` | Kullanıcı girişten vazgeçti |
| `state` | Giriş bu tarayıcıda başlatılmamış ya da 10 dakikayı aştı |
| `token` / `signature` / `nonce` / `claims` | Microsoft'tan gelen kimlik doğrulanamadı |
| `domain` | E-posta izinli alan adlarında değil ya da başka firmaya ait |
| `not_invited` | Hesap yok ve otomatik oluşturma kapalı |
| `inactive` | Hesap ESENN'de devre dışı |

## Entra ID'de uygulama kaydı (BT ekibi, ~10 dakika)

1. Microsoft Entra yönetim merkezi → **Uygulama kayıtları** → **Yeni kayıt**. Ad: `ESENN`. Desteklenen hesaplar: **Yalnızca bu kuruluş dizinindeki hesaplar**.
2. **Yeniden yönlendirme URI'si**: platform **Web**, adres ESENN'de Admin > Ayarlar > Kimlik ekranında yazan `.../api/auth/sso/callback`.
3. **Genel bakış** sayfasından **Uygulama (istemci) kimliği** ve **Dizin (kiracı) kimliği**ni alın.
4. **Sertifikalar ve gizli diziler** → **Yeni istemci gizli dizisi** → değeri kopyalayın (bir kez gösterilir).
5. İsteğe bağlı, rol eşlemesi için: **Belirteç yapılandırması** → **Grup talebi ekle** → Güvenlik grupları. Grupların nesne kimliklerini ESENN'de rol eşlemesine yazın.

ESENN'de Admin > Ayarlar > Kimlik:

| Alan | Değer |
|---|---|
| Yetkili (authority) | `https://login.microsoftonline.com/<Dizin kimliği>/v2.0` — `common` / `organizations` kabul edilmez (her Microsoft hesabı girebilirdi) |
| İstemci kimliği / gizli anahtar | 3. ve 4. adımdan. Gizli anahtar şifreli saklanır, ekrana geri gelmez |
| Alan adları | `anka.com, anka.com.tr` — bir alan adı tek firmada olabilir |
| Otomatik oluştur | İlk girişte hesap yoksa Çalışan olarak açılır |
| Zorunlu | Şifreyle giriş kapanır. **Admin'ler hariç**: Microsoft erişilemezse firma kilitlenmesin |
| Grup → rol | Örn. `IT-Destek` grubu → Destek uzmanı. Birden çok eşleşmede en yetkili rol; eşleşme yoksa rol değişmez |

"Bağlantıyı test et" sağlayıcının keşif belgesine ulaşıp imza anahtarlarını okur.

## Güvenlik notları

- Gizli anahtar ve giriş durumu ASP.NET Data Protection ile şifreli (`keys` birimi — yedekleyin).
- İki adımlı doğrulama Microsoft'ta yapılır; Microsoft ile girişte ESENN ayrıca kod istemez.
- Grup eşlemesi rolü değiştirirse kullanıcının eski oturumları kapanır.

## Uçlar

| Uç | Ne yapar |
|---|---|
| `GET /api/auth/sso/discover?email=` | `{sso, required, provider}` |
| `GET /api/auth/sso/start?email=&remember=` | Microsoft'a yönlendirir |
| `GET /api/auth/sso/callback` | Dönüş (sadece Microsoft çağırır) |
| `GET` / `PUT /api/admin/sso` | Admin: ayarlar (`redirectUri` Entra'ya yazılacak adres) |
| `POST /api/admin/sso/test` | Admin: bağlantı testi |
| `POST /api/auth/login` | Zorunlu modda Admin olmayana `403 {code:"sso_required"}` |
