# Okul / kişisel Microsoft hesabıyla grup çalışma alanı

ESENN sadece şirketler için değil. Öğrenciler bir şirket kurmadan **okul hesabı** (üniversitenin Microsoft 365 hesabı) ya da **kişisel Microsoft hesabıyla** (outlook.com, hotmail.com) girip grup ödevlerini yönetebilir: projeler, görevler, sprint, akıllı atama ve yapay zekâ asistanı aynı şekilde çalışır.

## Akış

1. **Grubu kuran öğrenci:** Microsoft ile giriş → "Çalışma alanı aç". Çalışma alanı oluşur ve kuran kişi yönetici olur.
2. **Katılma kodu:** Ayarlar → "Katılma kodu üret" (`ESN-7K2Q-9MXD`). Kod grup arkadaşlarıyla paylaşılır.
3. **Grup arkadaşları:** Microsoft ile giriş → "Koda katıl" → kodu girer. Çalışma alanına üye olarak katılır.
4. Çalışma alanında **her üye proje açabilir**. Şirketlerde bu yetki yalnızca yöneticilerde. Her ödev ayrı bir projedir ve projeyi yalnızca üyeleri görür. Bir ders için tek bir çalışma alanı açılıp her grup ayrı bir proje olarak yönetilebilir.

## Uçlar

| Uç | Ne |
|---|---|
| `GET /api/auth/microsoft/status` | `{ enabled, allowNewWorkspaces }`: arayüz düğmeyi gösterip göstermeyeceğini buna göre bilir |
| `GET /api/auth/microsoft/start?intent=login\|create\|join&workspace=…&code=…&remember=` | Microsoft'a yönlendirir |
| `GET /api/auth/microsoft/callback` | Dönüş; oturum çerezleri açılır, `/sso/complete` adresine gidilir. Hata durumunda `/login?ms_error=…` |
| `GET /api/workspace` | Çalışma alanı bilgisi (tür, üye sayısı, kod açık mı) |
| `POST /api/workspace/join-code` | Yeni katılma kodu (yönetici). Kod yalnızca bu yanıtta görünür |
| `DELETE /api/workspace/join-code` | Kodu kapat |
| `PUT /api/workspace/name` | Çalışma alanının adını değiştir |

`ms_error` değerleri: `not_configured`, `cancelled`, `state`, `token`, `signature`, `nonce`, `claims`, `no_account` (hesap yok: arayüz "aç / katıl" seçeneğini sunar), `bad_code`, `already_member`, `company_account`, `email_unverified`, `other_microsoft_account`, `workspaces_closed`, `inactive`.

## Güvenlik: neden bu kadar dikkatli?

Şirket girişi tek bir firmanın Microsoft kiracısına bağlıdır. Bu giriş ise **her** Microsoft kiracısından gelen hesabı kabul eder (`common`). Bu esneklik üç risk getirir; üçü de kapatıldı:

| Risk | Önlem |
|---|---|
| Başka bir kiracının jetonu, yayıncı bilgisi değiştirilerek kabul ettirilir | Yayıncı (`iss`), şablonun **jetonun kendi `tid`'iyle** doldurulmuş hâliyle birebir karşılaştırılır. İmza, hedef (`aud`), süre ve tek kullanımlık `nonce` da doğrulanır; giriş PKCE ile yapılır |
| **nOAuth:** saldırgan kendi Entra kiracısında kurbanın e-postasını tanımlayıp onun hesabına girer | Hesap kimliği e-posta değil, **(tid, oid)** çiftidir. E-posta mevcut bir hesaba bağlanacaksa yalnızca **doğrulanmışsa** kabul edilir: kişisel Microsoft hesabı ya da Microsoft'un "alan adı sahibi doğrulandı" (`xms_edov`) işareti |
| Bu girişle bir **şirket** hesabına girilip şirketin kuralları (zorunlu kurumsal giriş, MFA) atlatılır | Şirket hesapları bu yoldan asla bağlanmaz (`company_account`). Şirketler kendi kurumsal girişini kullanır |

Ek önlemler:
- Katılma kodu veritabanında yalnızca **özet** (SHA-256) olarak tutulur. Okunurken karışan harfler (O/0, I/1/L) tolere edilir, 40 bit rastgeledir.
- Giriş uç noktası hız sınırı altındadır.
- Şirketlere katılma kodu verilmez.
- Çalışma alanları da firma ayrımı (RLS) altındadır: bir grup başka grubun verisini göremez.

## Kurulum (bir kez, ekipten biri)

1. [Entra yönetim merkezi](https://entra.microsoft.com) → Uygulama kayıtları → Yeni kayıt.
   - **Desteklenen hesap türleri:** "Herhangi bir kuruluş dizinindeki hesaplar ve kişisel Microsoft hesapları"
   - **Yönlendirme URI'si (Web):** `http://localhost:5173/api/auth/microsoft/callback` (canlıda kendi adresiniz)
2. Sertifikalar ve gizli diziler → Yeni istemci gizli dizisi.
3. Belirteç yapılandırması → İsteğe bağlı talep ekle → ID → `xms_edov`. Bu adım okul e-postalarının doğrulandığını işaretler; yapılmazsa okul hesapları yeni çalışma alanı açabilir ve koda katılabilir, ama e-postayla eski bir hesaba bağlanamaz.
4. `.env` dosyasına şunları yazın, sonra `docker compose up -d`:
   ```
   MS_PERSONAL_CLIENT_ID=<Uygulama (istemci) kimliği>
   MS_PERSONAL_CLIENT_SECRET=<gizli dizi değeri>
   ```

Ayarlanmadıysa canlıda özellik kapalıdır: `status.enabled = false` döner ve arayüz düğmeyi göstermez.

### Kayıt olmadan deneme (sadece geliştirme ortamı)

Entra kaydı açılamıyorsa (kart istemesi, okulun yönetim sayfalarını kapatması gibi) akışın tamamı yerelde denenebilir:
`APP_ENV=Development` ve kimlik bilgileri boşken **deneme modu** kendiliğinden açılır (`MS_DEMO=false` ile kapatılır).
Microsoft'a gidilmez; "Okul / kişisel Microsoft hesabıyla gir" düğmesi `/ms-demo` ekranını açar, oradan hazır bir deneme
hesabı seçilir ya da e-posta yazılır. Seçilen hesap gerçek akışla aynı kurallardan geçer: hesapsız giriş, çalışma alanı
açma, kodla katılma, tekrar katılım, şirket hesabı ve doğrulanmamış okul e-postası. Gerçek kayıt eklendiğinde ya da
Production ortamında deneme modu her zaman kapalıdır ve `/api/auth/microsoft/demo-callback` 404 döner. Smoke:
"Okul/kişisel Microsoft: deneme modunda uçtan uca akış".

## Sınırlar

- Bir e-posta adresi sistemde tek bir hesaba aittir. Bu yüzden bir öğrenci aynı hesapla iki ayrı çalışma alanına üye olamaz. Önerilen kullanım: ders başına tek çalışma alanı, her grup ödevi ayrı bir proje.
- Okul hesabıyla açılan çalışma alanı okulun Microsoft yönetimine bağlı değildir. Okul hesabı kapansa bile çalışma alanı kalır; yönetici üyeyi pasifleştirebilir.

Testler: `PersonalMicrosoftTests` (yayıncı doğrulaması, kimlik, e-posta doğrulama kuralı, katılma kodu). Smoke: "Okul/kişisel Microsoft girişi ve çalışma alanı". Gerçek girişin uçtan uca denenmesi için Entra uygulama kaydı gerekir.
