# Çerezli oturum (httpOnly) — nasıl çalışır, frontend nasıl geçer

**Neden:** Token `localStorage`'da dururken sayfaya sızan tek bir zararlı betik (XSS) onu okuyup başka bilgisayardan oturumu kullanabilir. Çerezli oturumda token'ı JavaScript hiç göremez.

## Çerezler

| Çerez | Ne | JavaScript okur mu | Yol | Ömür |
|---|---|---|---|---|
| `esenn_at` | Erişim token'ı (JWT) | Hayır (HttpOnly) | `/` | 15 dk |
| `esenn_rt` | Yenileme anahtarı, her kullanımda değişir | Hayır (HttpOnly) | `/api/auth` | Beni hatırla: 7 gün · yoksa tarayıcı kapanınca |
| `esenn_csrf` | CSRF anahtarı | **Evet** | `/` | `esenn_rt` ile aynı |

Hepsi `SameSite=Strict`; HTTPS'te `Secure`.

## Akış

1. `POST /api/auth/login` (ya da `login/mfa`) → çerezler gelir. Gövdede `user` döner; `token` sadece `AUTH_BODY_TOKEN=true` iken (geçiş dönemi).
2. Sonraki istekler: çerez kendiliğinden gider. **Değiştiren** her istekte (POST/PUT/PATCH/DELETE) `X-CSRF-Token: <esenn_csrf çerezinin değeri>` başlığı zorunlu; yoksa `403 {code:"csrf"}`.
3. 15 dk sonra `401` → `POST /api/auth/refresh` (CSRF başlığıyla) → yeni çerezler, isteği tekrarla. Yenileme de `401` dönerse giriş ekranına.
4. Çıkış: `POST /api/auth/logout` (CSRF başlığıyla).
5. SignalR: `accessTokenFactory` gerekmez; tarayıcı çerezi bağlantıda kendisi gönderir.

**Çalıntı tespiti:** Kullanılmış (eski) bir yenileme anahtarı 30 saniyeden sonra tekrar gelirse kullanıcının bütün oturumları kapanır ve kendisine bildirim gider (`401 {code:"session_reused"}`). 30 saniye içi aynı anda yenileyen iki sekme içindir, sorun sayılmaz.

**Anında kapatma:** Her token bir oturum kaydına bağlıdır. Çıkış, "bu cihazı kapat", şifre değişikliği, tüm cihazlardan çıkış ve Admin'in MFA sıfırlaması, token'ın süresi dolmasını beklemeden etkili olur.

## Uçlar

| Uç | Ne yapar |
|---|---|
| `POST /api/auth/refresh` | Yenileme anahtarını döndürür, yeni erişim çerezi verir |
| `POST /api/auth/logout` | Bu cihazın oturumunu kapatır, çerezleri siler |
| `GET /api/auth/sessions` | Açık oturumlar: cihaz (tarayıcı · işletim sistemi), IP, açılış, son kullanım, `current` |
| `DELETE /api/auth/sessions/{id}` | O cihazdaki oturumu kapatır |
| `POST /api/auth/logout-all` | Tüm cihazlardan çıkış |

## Frontend geçiş listesi (Elif Sude)

- [ ] `api.ts`: axios `withCredentials: true`; `Authorization` başlığını ve `tokenStore`'u kaldır.
- [ ] axios istek önleyici: yöntem GET değilse `X-CSRF-Token` = `document.cookie`'deki `esenn_csrf`.
- [ ] axios yanıt önleyici: `401` gelince tek seferlik `POST /api/auth/refresh`, başarılıysa isteği tekrarla; aynı anda gelen 401'ler tek yenilemeyi beklesin.
- [ ] Uygulama açılışında `GET /api/auth/me`: `401` ise önce `refresh` dene, olmazsa giriş ekranı.
- [ ] Çıkış: `POST /api/auth/logout`.
- [ ] `live.ts`: `accessTokenFactory` kaldır, `withCredentials: true`.
- [ ] Profil > Güvenlik: "Açık oturumlar" listesi + "Bu cihazı kapat".
- [ ] Hepsi bitince `.env`: `AUTH_BODY_TOKEN=false` ve smoke testi.

Geliştirmede Vite (5173) ile API (5235) farklı adres: çerezlerin gitmesi için Vite `server.proxy` ile `/api` ve `/hubs` aynı adrese alınmalı. Docker'da nginx bunu zaten yapıyor.
