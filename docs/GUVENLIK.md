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
| Şifre | "şifre:", "parola=", "şifrem Abc123" gibi kalıplar ("şifremi unuttum" yakalanmaz) | `[gizlendi]` |
| Telefon | Türkiye cep numarası | Gizlenmez, yazarken bilgi verilir (geri arama için gerekir) |

- **Nerede:** talep başlığı/açıklaması, mesajlar, çözüm notu, e-postayla gelen talepler, iş kayıtları ve yorumları, bilgi bankası makaleleri, asistan soruları.
- **Üç katman:** tarayıcı yazarken uyarır ("Şimdi gizle"), API kaydederken gizler, RAG servisi modele/indekse/cevaba giden metni tekrar gizler (eski kayıtlar için).
- **Rapor:** Ayarlar > KVKK veri kalkanı. Hangi türden kaç veri gizlendiği; değerin kendisi hiçbir yerde tutulmaz.
- **Geçmiş kayıtlar:** Admin "Geçmiş kayıtları tara" ile önce sayar, onaylarsa gizler (geri alınamaz).

## Kurulumda firmanın yapması gerekenler

- Sunucu diskini şifreleyin (BitLocker / LUKS): `backups/` klasöründeki günlük yedekler tüm veriyi içerir.
- Uygulamayı HTTPS arkasında yayınlayın (kurumun ters proxy'si ya da sertifikalı nginx); HTTPS'te tarayıcıya HSTS başlığı otomatik gider.
- Gerçek e-posta kanalında (SMTP/IMAP) sağlayıcının SPF/DKIM doğrulamasını açık tutun; e-postayla gelen talepte gönderen adresi bu doğrulamaya dayanır.
