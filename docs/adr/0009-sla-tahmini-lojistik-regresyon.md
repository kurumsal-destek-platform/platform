# ADR-0009: SLA tahmini için açıklanabilir model: lojistik regresyon

**Durum:** Kabul · **Tarih:** 2026-12-23

## Bağlam
Destek ekibi, açılan bir talebin çözüm süresini aşıp aşmayacağını önceden bilmek istiyor. Model her firmanın kendi geçmişinden öğrenmeli (firmalar arası veri karışmamalı), birkaç yüz talep gibi az veriyle çalışmalı ve "neden riskli?" sorusuna cevap verebilmeli.

## Karar
- Paketsiz C# lojistik regresyon (L2, sınıf ağırlıklı), firma başına her gece eğitilir.
- Yalnızca açılış anında bilinen özellikler (veri sızıntısı yok); zamana göre eğitim/test ayrımı.
- En az 300 talep ve her sınıftan 30 örnek yoksa model kurulmaz ("yetersiz veri" denir).

## Değerlendirilen alternatifler
| Seçenek | Neden seçilmedi |
|---|---|
| Gradyan artırmalı ağaçlar (XGBoost/LightGBM) | Az veride ezberleme eğilimi; açıklama için ek araç (SHAP) gerekir; ek bağımlılık. Benzetimde lojistik regresyon zaten teorik üst sınıra ulaştı |
| Yerel dil modeline sormak | Olasılık üretmez, tutarsız, yavaş; ölçülebilir başarısı yok |
| Kural tabanlı ("Kritik ise riskli") | Etkenlerin birlikte etkisini ve firmaya özgü örüntüleri yakalayamaz |

## Sonuçlar
- Her tahminin nedeni okunabilir (odds oranları); destek ekibi modele güvenebilir ya da itiraz edebilir.
- Benzetim doğrulamasında AUC 0,717, ulaşılabilecek en iyi değere eşit. Ayrıntı: [SLA-TAHMINI.md](../SLA-TAHMINI.md).
- Bedel: doğrusal model; özellikler arası karmaşık etkileşimleri (ör. "Kritik + hafta sonu" birlikte) ayrıca öğrenmez.
