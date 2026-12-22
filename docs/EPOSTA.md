# Gerçek e-posta (IMAP + SMTP)

**Ne çözer:** Çalışanlar destek@sirket.com adresine yazar, e-posta talep olur; destek ekibinin cevabı e-postayla döner, çalışanın yanıtı talebe eklenir. Demo'da bu iş Mailpit'le yapılıyordu; artık şirketin gerçek posta kutusu bağlanabiliyor.

## Kurulum (.env)

| Ayar | Gmail / Google Workspace | Outlook / Exchange Online |
|---|---|---|
| `IMAP_HOST` | `imap.gmail.com` | `outlook.office365.com` |
| `IMAP_PORT` | `993` | `993` |
| `IMAP_USER` / `IMAP_PASSWORD` | destek adresi + uygulama şifresi | destek adresi + şifre (kiracıda IMAP açık olmalı) |
| `SMTP_HOST` / `SMTP_PORT` / `SMTP_SSL` | `smtp.gmail.com` / `587` / `true` | `smtp.office365.com` / `587` / `true` |
| `SUPPORT_ADDRESS` | destek adresi | destek adresi |
| `MAIL_REQUIRE_AUTH` | `true` önerilir | `true` önerilir |

`IMAP_HOST` doluysa API her `IMAP_POLL_SECONDS` saniyede (varsayılan 60) gelen kutusunu okur. Okunmamış e-postalar önce okundu işaretlenir (hata olsa bile aynı e-posta tekrar tekrar işlenmez), sonra talebe çevrilir. Sistem durumu ekranında son okuma zamanı ve varsa hata görünür.

## Neler var

- **Paket yok:** küçük bir IMAP istemcisi (TLS, sertifika doğrulamalı) ve MIME çözücü projenin içinde. Türkçe karakterli şifre için AUTHENTICATE PLAIN kullanılır.
- **Çözücü:** Türkçe kodlanmış konu ve adlar (UTF-8, iso-8859-9, windows-1254), quoted-printable / base64, çok parçalı e-postalar, sadece HTML olanlar (metne çevrilir), iletilen e-postalar.
- **Ekler talebe eklenir:** portaldaki kurallarla (izinli türler, en fazla 100 MB, bir e-postada en fazla 10 ek). Eklenmeyenler talebe iç not olarak yazılır. Dosya adında yol olamaz. 30 MB'tan büyük e-posta atlanır.
- **Sahte gönderen reddi:** "Kimden" satırı kolayca uydurulur. Alıcı sunucunun yazdığı `Authentication-Results` başlığında DMARC başarısızsa ya da SPF/DKIM'in hiçbiri geçmeyip biri başarısızsa e-posta talep açmaz ve denetim kaydına "E-posta reddedildi" yazılır. `MAIL_REQUIRE_AUTH=true` iken bu başlığı hiç olmayan e-postalar da reddedilir.
- **KVKK kalkanı** e-posta konusu ve gövdesinde de çalışır (önceden vardı).
- Mailpit (demo) de artık ham e-postayı aynı çözücüyle okur: demo'da da ekler talebe gelir.

Sadece firmada kayıtlı, aktif kullanıcılar e-postayla talep açabilir (değişmedi).
