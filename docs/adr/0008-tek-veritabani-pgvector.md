# ADR-0008: İş verisi ve vektörler için tek veritabanı (PostgreSQL + pgvector)

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
RAG, belge parçalarının gömme vektörlerini saklayıp benzerlik araması yapmak ister. Ayrı vektör veritabanları (Qdrant, Weaviate, Pinecone…) bu iş için tasarlanmıştır.

## Karar
Vektörler de iş verisiyle aynı PostgreSQL'de, pgvector eklentisiyle tutulur. Anlamsal arama sonuçları, anahtar kelime (BM25) aramasıyla birleştirilir.

## Değerlendirilen alternatifler
| Seçenek | Neden seçilmedi |
|---|---|
| Ayrı vektör veritabanı | Ek servis, ek yedek, ek güvenlik yüzeyi; firma ayrımı iki yerde ayrı ayrı uygulanmalı; tutarlılık iki sistem arasında |
| Bulut vektör servisi | Veri firmadan çıkar ([ADR-0003](0003-yerel-yapay-zeka.md)) |

## Sonuçlar
- Tek yedek, tek bağlantı, tek erişim denetimi; belge ile vektörü aynı işlemde yazılabilir.
- Hedef ölçekte (firma başına on binlerce belge parçası) yeterli performans.
- Bedel: milyonlarca vektörde özel vektör veritabanları daha hızlı olabilir; o ölçekte yeniden değerlendirilir.
