# Akıllı görev atama

Proje işlerini kime vereceğini sistem önerir, istenirse kendisi atar. Ayrıca sprinti ekibe dağıtır ve sprintin zamanında bitme olasılığını hesaplar.

## Nasıl karar verir: eleme → puan → karar

**1. Eleme.** Aşağıdaki kişiler aday olamaz; nedeni de gösterilir:

| Neden | Açıklama |
|---|---|
| Proje üyesi değil | |
| Hesabı pasif | |
| İzinde | Bugünü kapsayan bir izin kaydı var |
| Kapasitesi dolu | Açık işlerin puanı + bu işin puanı > haftalık kapasite × 2 |

**2. Puan (0–1, mutlak).** Dört bileşenin ağırlıklı toplamı:

| Bileşen | Ağırlık | Nasıl hesaplanır |
|---|---:|---|
| Benzer iş deneyimi | 0,40 | Bu işe benzeyen, kişinin **bitirdiği** işlerin benzerlik toplamı. Doygun ölçek: üç güçlü benzer iş ≈ 0,9 |
| Uzmanlık | 0,25 | Kişinin uzmanlık alanlarının işin etiket, başlık ya da açıklamasında geçmesi. İki eşleşme tam puan |
| Yük | 0,20 | 1 − açık puan / kapasite |
| Hız | 0,15 | Son 8 haftada haftalık bitirdiği puan, ekipteki en hızlıya göre |

**Benzer işler** önce RAG servisinden (`/similar-items`, bge-m3 ile anlam benzerliği) alınır. RAG kapalıysa ya da bu uç henüz yoksa kelime benzerliğine düşülür. Yanıttaki `source` alanı hangisinin kullanıldığını söyler (`rag` / `kelime`).

**3. Karar.** Otomatik atama için iki koşul birlikte aranır:
- En iyi adayın puanı **≥ 0,55** olmalı.
- İkinci adayla arasındaki fark **≥ 0,12** olmalı.

Koşullar sağlanmazsa yöneticiye öneri gider ve nedeni yazılır: "En iyi aday zayıf" ya da "İlk iki aday çok yakın".

### Bilinçli tasarım kararları (plandaki uyarılar)

- **Uyum yüzdesi değil, mutlak puan.** Destek taleplerindeki "uyum %" adayların birbirine göre sırasından hesaplanıyor. Bu yüzden herkes zayıfsa bile en iyisi %95 görünebiliyor. Atama motoru, adaylardan bağımsız mutlak bir puan kullanır; zayıf bir lider otomatik atanmaz. Bu durum `Score_is_absolute_so_a_weak_leader_is_not_auto_assigned` testiyle güvence altında.
- **SLA şişmez.** Otomatik atama yalnızca proje işlerine dokunur. Destek taleplerindeki "ilk yanıt verildi" alanına hiçbir etkisi yoktur.
- **Hep aynı kişi seçilmez.** Kapasite sınırı kesin bir elemedir. Yük, puanın %20'sini oluşturur. Sprint dağıtımında her atamadan sonra kişinin yükü güncellenir.

## Kayıt: her karar izlenebilir

`AssignmentDecisions` tablosu şunları tutar: önerilen kişi, puanı, ikinci adayın puanı, gerekçeler, tüm adaylar ve elenenler, sonuç ve kararı veren. Sonuç şunlardan biridir:
- **pending:** öneri gösterildi, karar verilmedi
- **accepted:** önerilen kişi atandı
- **overridden:** başka biri atandı
- **auto:** sistem atadı
- **undone:** otomatik atama geri alındı

Sonradan başka birine verilen işler ayrıca `ChangedLater` ile işaretlenir. Tablo firma ayrımı (RLS) altındadır.

## Uçlar

| Uç | Kim | Ne |
|---|---|---|
| `GET /api/items/{key}/assignment-suggestions` | Proje üyesi | Adaylar, puan bileşenleri, gerekçeler, elenenler, karar açıklaması |
| `PUT /api/items/{key}/assignee` | Proje yöneticisi | (mevcut) "Ata" düğmesi; öneri kabul mü, başkası mı, kaydedilir |
| `POST /api/items/{key}/undo-auto-assign` | Proje yöneticisi | Otomatik atamayı geri al |
| `GET /api/items/{key}/assignment-history` | Proje üyesi | Bu işin atama kararları ("neden bu kişi?") |
| `PUT /api/projects/{key}/assignment-mode` | Proje yöneticisi | `off` / `suggest` / `auto` |
| `GET /api/projects/{key}/team-load` | Proje üyesi | Kişi başına kapasite, açık puan, yük %, hız, izinler |
| `GET /api/projects/{key}/assignment-stats` | Proje yöneticisi | Kabul oranı, otomatik atamaların korunma oranı |
| `PUT /api/users/{id}/capacity` | Kişinin kendisi, yönetici | Haftalık kapasite, uzmanlık alanları |
| `GET/POST/DELETE /api/users/{id}/absences` | Kişinin kendisi, yönetici | İzinler |
| `POST /api/sprints/{id}/distribute/preview` | Proje yöneticisi | Sprinti dağıt: önizleme (kimseye atanmaz) |
| `POST /api/sprints/{id}/distribute/apply` | Proje yöneticisi | Yöneticinin düzelttiği listeyi uygula |
| `GET /api/sprints/{id}/forecast` | Proje üyesi | Monte Carlo sprint riski |

Yeni iş açılırken (`POST /api/projects/{key}/items`) kişi seçilmediyse ve proje `auto` modundaysa, karar netse iş atanır. İş yanıtında `autoAssigned: true` gelir; bildirimde "(otomatik atandı)" yazar. `suggest` modunda öneri kaydedilir ve iş penceresi açılınca gösterilir.

## Sprinti dağıt

Sprintteki atanmamış işler önce acil, sonra büyük işten başlayarak sırayla ele alınır. Her iş için motor çalışır ve en iyi aday seçilir. Seçilen kişinin yükü o anda artırılır, böylece bir sonraki iş için kapasitesi düşer. Önizleme kimseye atama yapmaz: yönetici değiştirip onaylar, öneriler de "kabul" ya da "değiştirildi" olarak kayda geçer.

## Sprint riski (Monte Carlo)

1. Son 42 günde ekibin her gün bitirdiği puan listelenir (iş bitmeyen günler 0).
2. 10.000 senaryo üretilir. Her senaryoda kalan her gün için geçmişten rastgele bir gün seçilir (bootstrap).
3. Sprint bitişine kadar toplam, kalan işi karşılıyorsa senaryo "zamanında" sayılır.

Çıktı örneği: "%72 olasılıkla zamanında biter". Yanında %50 ve %85 olasılıklı bitiş tarihleri verilir. Son 6 haftada 3'ten az iş bitmişse "yetersiz veri" denir.

Etiketler: ≥ %80 **Yolunda** · %50–80 **Riskli** · < %50 **Yetişmesi zor**.

## Ölçüm (sentetik veri)

Demo verisinde yalnızca 33 proje işi olduğu için ölçüm **sentetik** bir proje geçmişinde yapıldı (`AssignmentSim`).

**Yöntem.** 600 iş zaman sırasıyla ele alındı, ilk 40 iş ısınma için kullanıldı. Her işte gerçek atanan gizlendi ve sistemin önerisiyle karşılaştırıldı. Sistem yalnızca o ana kadar **bitmiş** işleri deneyim, o an **açık** işleri yük olarak gördü; geleceğe ait bilgi kullanılmadı.

**Sentetik geçmişin varsayımları.** 6 kişilik ekip, 6 konu alanı, her kişinin 1–2 uzmanlığı var. İşlerin dağılımı:
- %65'i uzmana gider (uzmanlar arasında en az yüklü olana),
- %20'si o an en az yüklü kişiye gider,
- %15'i rastgele birine gider.

Uzmanlar işi daha hızlı bitirir.

**Sonuç.** 5 farklı veri seti, ortalama ± standart sapma:

| Yöntem | Gerçek atanan ilk öneride | İlk 3 öneride |
|---|---:|---:|
| **ESENN atama motoru** | **%53,3 ± 2,4** | **%80,0 ± 1,0** |
| ESENN, uzmanlık listesi olmadan (sadece geçmiş) | %47,6 ± 3,1 | %78,5 ± 1,1 |
| En az yüklü kişiye ata | %37,3 ± 2,9 | %69,2 ± 2,8 |
| Rastgele | %15,7 ± 1,3 | %49,3 ± 1,2 |

**Yorum.**
- Motor, "en az yüklü kişiye ata" yönteminden ilk öneride yaklaşık 16 puan daha iyi.
- Uzmanlık listesi hiç doldurulmasa bile sistem geçmişten öğrenerek bu yöntemi geçiyor.
- %100'e ulaşılamaz: sentetik geçmişte işlerin %15'i bilerek rastgele dağıtıldı.
- **Bunlar sentetik sonuçlardır.** Gerçek başarı, firmanın kendi verisinde `assignment-stats` ile ölçülür: kabul oranı ve otomatik atamaların korunma oranı.

Testler: `AssignmentTests` (19 test: eleme, mutlak puan, karar kuralı, ölçüm, Monte Carlo). Smoke: "Akıllı görev atama", "Sprint riski".

## RAG sözleşmesi: Naciye için

```
POST /similar-items
{ "tenant_id", "project_id", "item_id", "title", "description", "labels": [], "only_done": true, "top_k": 12 }
→ [ { "id": "<WorkItemId>", "score": 0.0–1.0 } ]     // ya da { "items": [...] }
```

- Proje işlerinin bge-m3 ile vektöre çevrilmesi RAG tarafındadır.
- Puanı 0,35'in altındaki sonuçlar kullanılmaz.
- Uç 4 saniyede yanıt vermezse ya da 404 dönerse kelime benzerliği kullanılır.

`/suggest-item` ve `/breakdown` uçları sonraki sürümdedir.
