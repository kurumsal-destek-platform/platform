# Yedekleme ve geri dönme

## Ne yedeklenir

| Ne | Nerede | Otomatik mi |
|---|---|---|
| Veritabanı (talepler, makaleler, kullanıcılar, denetim kaydı, vektörler) | `backups/platform-YYYYAAGG-SSDD.dump` | Evet: açılışta ve 24 saatte bir, son 7 gün |
| Talep ekleri (`uploads` birimi) | — | **Hayır**, aşağıdaki komutla |
| Şifre çözme anahtarları (`keys` birimi) | — | **Hayır**, aşağıdaki komutla |
| `.env` (JWT, RAG ve denetim zinciri anahtarları) | — | **Hayır**, güvenli bir yerde elle saklayın |

`keys` birimi olmadan veritabanı geri gelir ama MFA anahtarları, SSO ve posta şifreleri **çözülemez**. `AUDIT_CHAIN_KEY` / `JWT_KEY` değişirse denetim zinciri doğrulaması başarısız olur. Anahtarları veritabanı yedeğiyle aynı yere koymayın.

```powershell
docker run --rm -v platform_uploads:/v/uploads:ro -v platform_keys:/v/keys:ro -v "${PWD}/backups:/b" pgvector/pgvector:pg16 tar -czf /b/dosyalar.tgz -C /v uploads keys
```

`backups/` klasörünü ayrıca **başka bir makineye** kopyalayın: disk bozulursa aynı diskteki yedek de gider.

## Yedek alınıyor mu?

```powershell
docker compose logs --tail 5 backup
```

`Yedek alındı: …` görülmeli. Servis veritabanı hazır olana kadar bekler, yedeği önce geçici dosyaya yazar, `pg_restore -l` ile okunabildiğini doğrular ve ancak ondan sonra adını verir. Başarısız olursa `YEDEK ALINAMADI` yazar ve 5 dakika sonra yeniden dener; eski yedekler ancak yenisi alınınca silinir.

> **Provada bulunan hata (22 Aralık 2026):** Eski sürüm bilgisayar açılırken veritabanı daha hazır değilken `pg_dump` çalıştırıyor, geriye **0 baytlık** bir `.dump` bırakıyor ve 24 saat yeniden denemiyordu. Her gün kapatılıp açılan bir bilgisayarda hiç geçerli yedek oluşmayabilirdi. 22 Aralık'tan önceki 0 baytlık dosyalar yedek değildir.

## Geri dönme provası

```powershell
powershell -ExecutionPolicy Bypass -File scripts\yedek-prova.ps1 -Onay
```

Uygulamayı durdurur, yeni yedek alır, yedeğin okunabildiğini denetler, veritabanını **siler**, yedekten kurar, bütün tabloların satır sayısını karşılaştırır, uygulamayı açar ve smoke testini çalıştırır. `-Onay` olmadan hiçbir şey yapmaz.

### Prova kaydı

| | |
|---|---|
| Tarih | 22 Aralık 2026 |
| Ortam | Geliştirme bilgisayarı, ayrı bir compose projesi (demo verisi, 1,2 MB yedek) |
| Yedek alma | 1,2 sn |
| Geri yükleme (silme dahil) | 3 sn |
| Silmeden uygulamanın açılmasına kadar | **7,8 sn** |
| Satır sayıları | 35 tablo, hepsi yedekten önceyle aynı |

Süre veriyle birlikte uzar; gerçek veriyle bir kez daha ölçün. Provayı ikinci bir kişi bu belgeye bakarak tekrarladığında tabloya eklenmelidir. Önerilen sıklık: üç ayda bir.

## Gerçek geri dönüş

**Aynı sunucuda** (veri bozuldu / yanlışlıkla silindi): `backups/` içinden dosyayı seçin.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\yedek-prova.ps1 -Onay -Yedek platform-20261222-0300.dump
```

**Yeni sunucuda:**

1. Repoyu ve eski `.env` dosyasını kopyalayın; yedek dosyalarını `backups/` klasörüne koyun.
2. `docker compose up -d --build` ile sistemi bir kez açın. Bu adım gerekli: veritabanı rolü `esenn_app` yedeğin içinde değildir, uygulama ilk açılışta oluşturur. Rol yoksa geri yükleme hata verir.
3. Ek ve anahtarları açın: `docker run --rm -v platform_uploads:/v/uploads -v platform_keys:/v/keys -v "${PWD}/backups:/b" pgvector/pgvector:pg16 tar -xzf /b/dosyalar.tgz -C /v`
4. Yukarıdaki `-Yedek` komutunu çalıştırın.

**En çok ne kadar veri kaybedilir:** son yedekten sonrası, yani en fazla 24 saat. Daha azı gerekiyorsa PostgreSQL WAL arşivleme kurulmalıdır (şu an yok).
