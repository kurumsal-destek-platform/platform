# ADR-0005: Oturum için httpOnly çerez + CSRF koruması

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
İlk sürümde erişim jetonu (JWT) tarayıcının localStorage'ında tutuluyordu. Sayfada çalışan herhangi bir betik (XSS, kötü niyetli bir tarayıcı eklentisi, ele geçirilmiş bir npm paketi) localStorage'ı okuyup oturumu çalabilir.

## Karar
- Erişim ve yenileme jetonları **httpOnly, SameSite=Strict** çerezlerde (HTTPS'te ayrıca Secure): JavaScript okuyamaz.
- CSRF'e karşı çift gönderim (double submit): okunabilir bir CSRF çerezi + her değiştiren istekte aynı değerin başlıkta gönderilmesi.
- Yenileme jetonu her kullanımda döner (rotation); eski jetonun tekrar kullanılması oturum ailesini iptal eder (çalınma tespiti).
- Oturumlar veritabanında (`UserSessions`): kullanıcı tüm cihazlardan çıkış yapabilir; şifre değişince tüm oturumlar düşer (security stamp).

## Değerlendirilen alternatifler
| Seçenek | Neden seçilmedi |
|---|---|
| localStorage'da JWT | XSS ile oturum çalınabilir |
| Bellekte JWT (sayfa yenilenince kaybolur) | Kullanıcı deneyimi kötü; yine de yenileme jetonu bir yerde saklanmalı |

## Sonuçlar
- XSS olsa bile oturum jetonu sayfadan okunamaz.
- Bedel: CSRF koruması gerekir; mobil/harici istemciler için gövdede jeton seçeneği ayarla açılabilir. Ayrıntı: [OTURUM.md](../OTURUM.md).
