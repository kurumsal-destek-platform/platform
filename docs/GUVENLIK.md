# Güvenlik ayarları

ESENN'i bir firmaya kurarken bu sayfadaki adımlar zorunludur. Repo herkese açık olduğu için varsayılan şifreler herkes tarafından bilinir.

## Canlı kurulum (Production)

`.env` dosyasında:

```
APP_ENV=Production
DEMO_DATA=false
ALLOW_SIGNUP=false                # sadece davetle kullanıcı
JWT_KEY=<en az 32 karakter, rastgele>
RAG_API_KEY=<en az 24 karakter, rastgele>
DB_PASSWORD=<güçlü şifre>
MAILPIT_AUTH=<kullanıcı:şifre>   # Mailpit kullanılıyorsa
```

`APP_ENV=Production` iken bu değerlerden biri boş ya da varsayılan bırakılırsa API **açılmaz** ve hangi ayarın eksik olduğunu yazar. Swagger da kapanır.

## Neyi nasıl koruyoruz

| Risk | Önlem |
|---|---|
| Veritabanına, API'ye, RAG'a ağdan doğrudan erişim | Portlar sadece `127.0.0.1`'e açık; dışarıdan tek giriş `5173` (nginx) |
| RAG servisinden firma verisi çekilmesi | `X-Internal-Key` anahtarı zorunlu, sabit zamanlı karşılaştırma; anahtar yoksa servis istek kabul etmez |
| Demo e-posta kutusundan şifre sıfırlama bağlantısı okunması | Mailpit kullanıcı adı/şifre ister |
| Varsayılan şifrelerle canlıya çıkılması | API açılışta kontrol eder, reddeder |
| Ek dosya ile saklı XSS (HTML/SVG yükleyip açtırma) | Dosya türü uzantıdan sunucu tarafında belirlenir, tehlikeli türler indirme olarak sunulur, `nosniff` |
| XSS, tıklama korsanlığı (clickjacking) | CSP, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy` (nginx + API) |
| Kaba kuvvet ve otomatik veri çekme | Giriş uçlarında IP başına 10/dk; tüm API'de kullanıcı (yoksa IP) başına 600/dk |
| Uç listesinin saldırgana verilmesi | Swagger sadece geliştirmede |
| Dev metinlerle veritabanını şişirme | İstek gövdesi en fazla 5 MB (dosya uçları hariç); başlık 200, açıklama 20.000 karakter — tüm uçlarda tek filtreyle |
| Hata mesajından iç bilgi sızması | Canlıda yığın izi/SQL gösterilmez; kullanıcıya takip numarası, ayrıntı loga |
| "Bu e-posta kayıtlı mı?" tahmini | Olmayan hesapta da şifre kontrolü kadar beklenir, aynı mesaj döner |
| Herkesin yeni şirket açması | `ALLOW_SIGNUP=false` ile kapatılır (tek firmaya kurulum) |
| Çalışanın bilinen sorunlardaki başka kişilerin taleplerini görmesi | Olay ekranında çalışana sadece kendi talebi listelenir |
| Aramada `%` / `_` ile tüm kayıtları tarama | Joker karakterler etkisizleştirilir, sorgu 100 karakterle sınırlı |

## Kontrol

`docker compose exec rag python scripts/smoke_test.py` güvenlik kontrollerini de çalıştırır: anahtarsız RAG isteği ve şifresiz e-posta kutusu 401 dönmeli, güvenlik başlıkları bulunmalı.

## KVKK veri kalkanı

Çalışanlar talebe farkında olmadan kişisel veri yazar ("TC'm 1234…, kartım 4111…, şifrem Yaz2024"). Kalkan bu verileri **kaydedilmeden önce** gizler:

| Veri | Nasıl tanınır | Kayıtta görünen |
|---|---|---|
| TC kimlik no | 11 hane + TC algoritması (rastgele sayılar yakalanmaz) | `•••••••••46` |
| Kart numarası | 13–19 hane + Luhn kontrolü | `•••• •••• •••• 1111` |
| IBAN | Ülke kodu + mod-97 kontrolü | `TR•• •••• … 1326` |
| Şifre | "şifre:", "parola=", "şifrem Abc123" gibi kalıplar ("şifremi unuttum" ve "şifresi gerekmez." yakalanmaz) | `[gizlendi]` |
| Telefon | Türkiye cep numarası | Gizlenmez, yazarken bilgi verilir (geri arama için gerekir) |

- **Nerede:** talep başlığı/açıklaması, mesajlar, çözüm notu, e-postayla gelen talepler, iş kayıtları ve yorumları, bilgi bankası makaleleri, asistan soruları.
- **Üç katman:** tarayıcı yazarken uyarır ("Şimdi gizle"), API kaydederken gizler, RAG servisi modele/indekse/cevaba giden metni tekrar gizler (eski kayıtlar için).
- **Rapor:** Ayarlar > KVKK veri kalkanı. Hangi türden kaç veri gizlendiği; değerin kendisi hiçbir yerde tutulmaz.
- **Geçmiş kayıtlar:** Admin "Geçmiş kayıtları tara" ile önce sayar, onaylarsa gizler (geri alınamaz).

## Kurulumda firmanın yapması gerekenler

- Sunucu diskini şifreleyin (BitLocker / LUKS): `backups/` klasöründeki günlük yedekler tüm veriyi içerir.
- Uygulamayı HTTPS arkasında yayınlayın (kurumun ters proxy'si ya da sertifikalı nginx); HTTPS'te tarayıcıya HSTS başlığı otomatik gider.
- Gerçek e-posta kanalında (SMTP/IMAP) sağlayıcının SPF/DKIM doğrulamasını açık tutun; e-postayla gelen talepte gönderen adresi bu doğrulamaya dayanır.

## İki adımlı doğrulama (MFA)

Telefon uygulamasıyla (Google Authenticator, Microsoft Authenticator vb.) 30 saniyede bir değişen 6 haneli kod. Standart: TOTP (RFC 6238).

- **Kullanıcı:** Profil > Güvenlik'ten açar; QR kodu okutur, ilk kodu girer, 10 tek kullanımlık kurtarma kodu alır (sadece bir kez gösterilir).
- **Giriş:** Şifre doğruysa oturum açılmaz, kod istenir. Yanlış kodlar da şifre gibi sayılır (5 hatada 15 dk kilit). Aynı kod ikinci kez kullanılamaz.
- **Şifre sıfırlama ve e-posta doğrulama** bağlantıları MFA'yı atlatamaz: MFA açıksa kod yine istenir.
- **Firma politikası:** Admin "MFA zorunlu" açarsa (önce kendi hesabında açmış olmalı), kurmamış kullanıcı kurulumu bitirene kadar başka hiçbir işlem yapamaz. Politika açıldığı anda tüm açık oturumlarda geçerlidir.
- **Telefon kayboldu:** Kurtarma koduyla girer. O da yoksa Admin, Kullanıcılar sayfasından MFA'yı sıfırlar; kullanıcının tüm oturumları kapanır, kendisine bildirim gider, denetim kaydına yazılır.
- **Saklama:** Gizli anahtar veritabanında şifreli durur (ASP.NET Data Protection); kurtarma kodlarının sadece özetleri tutulur. Şifre çözme anahtarları API'nin `keys` biriminde: **veritabanı yedeğiyle birlikte bu birimi de yedekleyin**, yoksa geri yüklemeden sonra herkesin MFA'sı Admin tarafından sıfırlanmalıdır.

| Uç | Ne yapar |
|---|---|
| `POST /api/auth/login` | MFA açıksa `{mfaRequired, mfaToken}` döner (5 dk, tek kullanımlık) |
| `POST /api/auth/login/mfa` | `mfaToken` + `code` (ya da `recoveryCode`) → oturum |
| `POST /api/auth/mfa/setup` | Gizli anahtar + QR adresi (`otpauthUri`) |
| `POST /api/auth/mfa/enable` | İlk kodla açar, kurtarma kodlarını döner |
| `POST /api/auth/mfa/disable` | Şifre + kod ister; firma zorunlu tutuyorsa kapanmaz |
| `POST /api/auth/mfa/recovery-codes` | Yeni 10 kod (eskiler geçersiz) |
| `PUT /api/auth/mfa/policy` | Admin: firma için zorunlu/serbest |
| `POST /api/users/{id}/mfa/reset` | Admin: kayıp telefon için sıfırlama |

## Oturum güvenliği

Ayrıntı ve frontend geçişi: [OTURUM.md](OTURUM.md). Özet: token httpOnly çerezde (JavaScript okuyamaz), 15 dakikalık erişim + her kullanımda değişen yenileme anahtarı, CSRF koruması (double-submit), çalıntı anahtar tespiti, cihaz bazında oturum listesi ve anında kapatma.
