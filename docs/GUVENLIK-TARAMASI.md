# Otomatik güvenlik taraması (OWASP ZAP)

OWASP ZAP, OWASP'ın açık kaynak web güvenlik tarayıcısıdır. Uygulamaya gerçek bir saldırgan gibi istek gönderir: SQL enjeksiyonu, XSS, yol geçişi (path traversal), komut enjeksiyonu, eksik güvenlik başlıkları, bilgi sızıntısı ve benzerlerini dener. ESENN'de iki tarama çalışır:

| Tarama | Hedef | Ne yapar |
|---|---|---|
| Pasif | Arayüz (`http://localhost:5173`) | Sayfaları gezer, yanıtları inceler: güvenlik başlıkları, çerez ayarları, bilgi sızıntısı, eski JS kütüphanesi |
| Aktif, oturum açmış | API'nin tüm uçları (OpenAPI tanımından, 122 uç) | Yönetici oturumuyla her parametreye saldırı yükleri gönderir (SQLi, XSS, NoSQLi, komut enjeksiyonu, SSRF, yol geçişi …) |

## Çalıştırma

- **Otomatik:** main'e her birleştirmede ve her pazartesi (`.github/workflows/guvenlik-taramasi.yml`). Yüksek riskli bulgu işi kırmızı yapar. Rapor: işin özet sayfası ve `guvenlik-taramasi` çıktısı (HTML).
- **Elle:** Actions → güvenlik taraması → Run workflow, ya da yerelde `bash security/zap/calistir.sh` (Docker gerekir).

Aktif tarama çıkış yapma, şifre değiştirme, iki adımlı doğrulama ve kullanıcıyı devre dışı bırakma gibi 23 ucu dışarıda bırakır (`security/zap/kapsam.py`), çünkü bunlar taramanın kendi oturumunu düşürür. Bu uçlar birim testleri ve smoke testiyle ayrıca denetlenir. Tarama sırasında kullanıcı başı dakikalık istek sınırı kaldırılır (`security/docker-compose.scan.yml`); yoksa uçların çoğu 429 döner ve gerçekten test edilmez.

## İlk tarama sonucu (22 Aralık 2026)

| | Yüksek | Orta | Düşük | Bilgi |
|---|---:|---:|---:|---:|
| Arayüz (pasif) | 0 | 3 | 4 | 5 |
| API (aktif, 1009 adres) | **0** | **0** | 4 | 4 |

API'de 117 saldırı kuralı **geçti** (SQL enjeksiyonu, XSS, komut enjeksiyonu, yol geçişi, SSRF, XXE, Log4Shell, Spring4Shell …).

### Bulgular ve yapılanlar

| Bulgu | Risk | Karar |
|---|---|---|
| `/api/problems?status=…%00…` ve `/api/kb/import` (iç içe bölümlerde) 500 döndü | Düşük | **Düzeltildi.** PostgreSQL metinde NUL karakterini kabul etmez; sorguda, gövdede ya da iç içe nesnelerde NUL olan istek artık 400 ile reddedilir (tüm uçlar için tek yerde: `SecurityHeaders` + `InputLimitsFilter`). Testler: `NulCharacterTests`, `NestedInputTests`. İkinci tarama ilk düzeltmeden sonra iç içe durumu yakaladı |
| Cross-Origin-Resource-Policy / Opener-Policy yok | Düşük | **Düzeltildi.** API ve nginx `same-origin` gönderir |
| CSP: joker yönerge (`connect-src ws: wss:`) | Orta | **Düzeltildi.** `connect-src 'self'` (CSP 3'te `'self'` aynı adresin WebSocket'ini de kapsar) |
| CSP: `style-src 'unsafe-inline'` | Orta | **Kabul.** Arayüz kütüphanesi (MUI/Emotion) stilleri çalışma anında ekler. Betik (`script-src`) için `unsafe-inline` yok; XSS'e karşı asıl koruma budur |
| Sub Resource Integrity yok | Orta | **Kabul / sonraki adım.** Sadece Google Fonts bağlantısı için; yazı tipleri yerel dosyaya taşınınca kalkar |
| Cross-Origin-Embedder-Policy yok | Düşük | **Kabul.** `require-corp` Google Fonts'u engeller; yazı tipleri yerelleşince eklenebilir |
| XSS zayıflığı (JSON yanıtında kalıcı) — `/api/canned-responses` | Düşük | **Yanlış alarm.** Kaydedilen metin JSON olarak (`application/json`, `nosniff`) döner ve arayüzde React tarafından kaçışlanarak gösterilir; API CSP'si `default-src 'none'` |
| Zaman damgası açığa çıkıyor (JS dosyası) | Düşük | **Yanlış alarm.** Derlenmiş kütüphane kodundaki sabit sayı |
| Hassas bilgi URL'de (`/api/approvals/by-token?token=`) | Bilgi | **Bilinçli.** E-postadaki onay bağlantısıdır; jeton tek kullanımlık, 7 gün geçerli, veritabanında özeti tutulur ve kullanmak için ayrıca giriş yapmak gerekir |
| Tarayıcı localStorage'da bilgi | Bilgi | Sadece tema/görünüm tercihi; oturum jetonu httpOnly çerezde (`docs/OTURUM.md`) |

Kurallar ve gerekçeleri: `security/zap/kurallar.tsv`.

## Sınırlar

Otomatik tarama mantık hatalarını (ör. bir firmanın başka firmanın verisini görmesi) bulamaz; bunlar için çok kiracılı erişim testleri birim testlerinde ve smoke testinde (`Firma izolasyonu (Mavi ↔ Anka)`, `YETKİSİZ DENEME` kayıtları) ayrıca vardır. Tarama bir sızma testinin (penetration test) yerine geçmez, onu tamamlar.
