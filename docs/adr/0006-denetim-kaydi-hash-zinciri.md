# ADR-0006: Değiştirilemez denetim kaydı: HMAC hash zinciri

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
Denetim kaydı ancak sonradan değiştirilemediğine güvenilebiliyorsa kanıt değeri taşır. Veritabanı yöneticisi ya da sistemi ele geçiren biri kendi izini silebilmemeli. Aynı zamanda KVKK silme hakkı, kişisel verinin (ad, IP) silinebilmesini gerektirir.

## Karar
- Her kayıt firma içi sıra numarası, önceki kaydın özeti ve kendi özetini taşır.
- Özet **HMAC-SHA256**'dır; anahtar veritabanında değil, sunucu yapılandırmasında. Veritabanını ele geçiren biri özetleri yeniden hesaplayamaz.
- Ad ve IP özete girmez (kimlik `UserId` ile girer). Anonimleştirme zinciri bozmaz.
- Aynı anda yazan istekler sırayı bozmasın diye firma başına PostgreSQL danışma kilidi + `(TenantId, Seq)` benzersiz indeksi.
- Saklama politikası eski kayıtları silerken zincirin yeni başlangıç noktasını kaydeder.

## Değerlendirilen alternatifler
| Seçenek | Neden seçilmedi |
|---|---|
| Düz SHA-256 zinciri | Veritabanına erişen biri tüm zinciri baştan hesaplayıp izini örtebilir |
| Blokzincir | Tek kurumun kendi kaydı için dağıtık uzlaşma gereksiz; maliyetli ve karmaşık |
| Yalnızca ekleme yapılabilen depolama (WORM) | Ek altyapı ister; KVKK anonimleştirmesiyle çatışır |

## Sonuçlar
- Satır değiştirme, silme ve araya ekleme tespit edilir; sunumda canlı gösterilebilir.
- Bilinen sınır: sondan silme zincirin içinden görülmez. Son özet dışarıda saklanmalı (sonraki adım: harici zaman damgası). Ayrıntı: [DENETIM-ZINCIRI.md](../DENETIM-ZINCIRI.md).
