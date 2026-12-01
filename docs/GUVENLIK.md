# Güvenlik ayarları

ESENN'i bir firmaya kurarken bu sayfadaki adımlar zorunludur. Repo herkese açık olduğu için varsayılan şifreler herkes tarafından bilinir.

## Canlı kurulum (Production)

`.env` dosyasında:

```
APP_ENV=Production
DEMO_DATA=false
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

## Kontrol

`docker compose exec rag python scripts/smoke_test.py` güvenlik kontrollerini de çalıştırır: anahtarsız RAG isteği ve şifresiz e-posta kutusu 401 dönmeli, güvenlik başlıkları bulunmalı.
