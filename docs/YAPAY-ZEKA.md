# Yapay zekâ özellikleri: tekrarlayan sorunlar ve doğal dille sorgu

Hepsi yerel modellerle (Ollama: `bge-m3`, `qwen2.5:3b`) çalışır; veri dışarı çıkmaz. Ortak ilke: **model karar vermez, önerir; söylediği denetlenir; denetimden geçmeyen gösterilmez.** Ölçümler: [`rag-service/eval/DEGERLENDIRME.md`](../rag-service/eval/DEGERLENDIRME.md).

## Tekrarlayan sorun tespiti — `POST /recurring`

İstek `{tenant_id, days, min_size=4, min_people=3}`.

1. Firmanın son N gündeki talepleri alınır (birleştirilmiş ve saklama süresi dolmuş olanlar hariç). `tenant_id` zorunludur ve her sorguda süzgeçtir.
2. `bge-m3` vektörleri **ortalama bağlantılı kümeleme** ile gruplanır; hata kodları farklı iki talebin benzerliği 0,20, kategorileri farklıysa 0,03 düşürülür; küme içi ortalama benzerlik `RECUR_THRESHOLD` (0,64) altına inecekse birleştirilmez. Benzemeyen talepler hiçbir kümeye girmez.
3. Kümenin merkezine en yakın 5 talepten dil modeli kısa ad üretir. Addaki her kelime taleplerde geçmiyorsa ad atılır, sık geçen kelimelerden ad yapılır.
4. Küme kimliği `rag_clusters` tablosunda saklanır. Üyelerin yarıdan fazlası ortaksa aynı kümedir: `is_new` yalnızca ilk 24 saat doğrudur, ad her gün değişmez.
5. Bir Olay'a ya da Problem'e bağlı talepler `linked_ticket_ids`'dedir. Geriye yeterli yeni talep kalmıyorsa küme `known_clusters`'a düşer.

Her kümede: `id, title, ticket_ids, linked_ticket_ids, is_new, first_seen, count, people, departments, first, last, this_week, last_week, trend, avg_resolution_hours, common_steps, sample_ids, similarity, weekly, spike, evidence`. `weekly` son 8 haftanın sayıları, `spike` son haftanın önceki ortalamaya oranı (artış yoksa `null`), `evidence` ortak hata kodları ve kelimelerdir. Metinler `pii.mask`'ten geçer.

Sonuç 5 dakika önbellektedir. Her gece 03.00'te (Türkiye) kümeler, adlar ve öneriler önceden hesaplanır. Gündüz ilk istekte ad üretimine en çok 8 saniye ayrılır, kalanı arka planda tamamlanır (backend 20 saniye bekler).

### Kök neden ve geçici çözüm — `POST /recurring/suggestion`

İstek `{tenant_id, ticket_ids, title?}` → `{suggestion: {root_cause, workaround, sources[]} | null, message, mode, article_gap}`.

- Dayanak yalnızca kümedeki **çözüm notları** ve ilgili **makaleler**dir. Kaynağı olmayan, kaynağında geçmeyen sayı/adres içeren ya da kelimelerinin %75'i kaynakta bulunmayan öneri atılır.
- `mode`: `model` (model yazdı, denetimden geçti) · `extract` (en sık işe yarayan çözüm notu, olduğu gibi) · `none` ("öneri yok").
- `article_gap` doluysa bu sorunun makalesi yoktur; içeriği `POST /api/insights/knowledge-gaps/draft` gövdesine uygundur (`topic`, `ticketIds`).

## Cümleden filtreye — `POST /parse-query`

İstek ve cevap [SAGLAMLASTIRMA.md](SAGLAMLASTIRMA.md)'deki sözleşmedir. Ek alanlar: `mode` (`rules | model | blocked | none`), `understood`, `date_label`, `ignored`, `message`.

| Adım | Kim yapar |
|---|---|
| Tarih, durum, öncelik, SLA, kişi, gruplama, ölçü | Kural (tarih hiçbir zaman modele bırakılmaz) |
| Kategori / departman adı | Firmanın gerçek listesi; Türkçe ek ve tek harflik yazım hatası toleransı |
| Kalan kelimeler hangi kategoriyi anlatıyor? ("photoshop isteyenler") | Firmanın benzer geçmiş talepleri oylar; kararsızsa dil modeline sorulur ve **ikisi aynıysa** kabul edilir. Etikette "(tahmin)" yazar |
| Hâlâ anlaşılamayan kelime | `ignored` ile döner, `confidence` düşer; arayüzde gösterilmelidir |

Model SQL üretmez, listede olmayan değer döndüremez. Kategori tahmininin toplam süresi 3,5 saniye ile sınırlıdır; aşılırsa kurallarla devam edilir.

**GPU'suz sunucuda süre:** 60 soruluk setin tamamını kurallar çözer (soru başına en çok 0,01 sn, model çağrısı yok). Modelin 10 saniyede cevap verdiği benzetimde en yavaş sorgu 3,54 sn sürdü (hedef < 4 sn). Model yetişmezse kategori tahmini devre dışı kalır, filtre yine döner.

Ekran kartsız gerçek ölçüm (25 Aralık 2026, GitHub Actions, AMD EPYC 9V45, 4 çekirdek, 16 GB, qwen2.5:3b; Ollama kaydında `library=cpu`, iki koşu):

| Ölçü | Sonuç |
|---|---|
| Model hızı | 22–24 token/sn |
| Cümleden filtre, 12 zor cümle | En yavaş 2,4–2,5 sn (hedef < 4 sn), doğruluk 9/12 (ekran kartıyla aynı) |
| Asistan cevabı, 4 soru | 9–16 sn |

Farklı işlemcili (Intel Xeon 6975P-C) bir makinedeki koşu daha yavaştı: 9,5 token/sn, en yavaş filtre 3,5 sn, asistan 15–26 sn. O koşuda aygıt kaydı alınmadığı için tabloya girmedi, ama eski sunucuda bu sürelere hazırlıklı olun. Asistanın yoğun kullanılacağı yerde ekran kartı önerilir.

## Sonuç özeti — `POST /summarize`

İstek `{tenant_id, chips[], total, metric, value?, groups: [{key, count, value?}], group_by?}` → `{summary, mode: model | template}`. Sayılar backend'in hesabıdır. Modelin cümlesi şu denetimlerden geçmezse şablon metin döner: her sayı girdide var mı, sayı doğru gruba mı yazılmış, süzgeçteki kişi/departman/dönem anılmış mı, metinde olmayan bir iddia eklenmiş mi.

## Backend ve arayüz bağlantıları

| RAG ucu | Backend | Ekran |
|---|---|---|
| `/recurring` | `GET /api/problems/candidates?days=30` | Tekrarlayan sorunlar (`/problems`) |
| `/recurring/suggestion` | `POST /api/problems/suggestion {ticketIds, title}` | Aynı ekranda "Kök neden öner" |
| `/parse-query` | `POST /api/ask-data {question}` | Cümleyle arama (`/ask-data`) |
| `/summarize` | `POST /api/ask-data/summary {chips, total, metric, value, groupBy, groups}` | Aynı ekranda, sonuçtan sonra gelir |

- Öneri yalnızca destek ekibine açıktır. Talep kimlikleri önce backend'de firmaya göre süzülür; başka firmanın kimliği RAG'e gitmez.
- Öneri, problemin kök neden / geçici çözüm alanlarına **kendiliğinden yazılmaz**; açıklamaya "doğrulanmadı" notuyla eklenir. Geçici çözüm kaydedildiğinde talep sahiplerine bildirim gittiği için bu kararı destek ekibi verir.
- Anlaşılamayan kelimeler (`ignored`) ekranda "dikkate almadım" diye gösterilir.
- RAG kapalıysa öneri en sık çözüm notuna düşer, özet gösterilmez.
- `is_new` ve `common_steps` RAG'den gelir, ekranda henüz kullanılmıyor.

## Yük altında

Ollama'ya aynı anda en fazla `MODEL_SLOTS` (2) çağrı gider; embedding dil modelinin önüne geçer. Sıra 20 saniyeyi aşarsa istek modelsiz tamamlanır: asistan makale parçasını, arama kelime sonucunu gösterir. Anlık durum: `GET /health` → `queue`.

Ölçüm (`eval/ask_load.py`, RTX 4060): 20 eşzamanlı asistan sorusunda 0 hata, aynı anda en çok 2 model çağrısı, medyan 13,4 sn, en yavaş 22,3 sn. 19 soru cevaplandı, 1 soruya "bilgim yok" dendi.

## Ollama kapalıyken

| Özellik | Davranış |
|---|---|
| Kümeleme | Kelime benzerliği (`mode: keyword`), kelimelerden ad |
| Öneri | En sık çözüm notu (`mode: extract`) |
| Cümleden filtre | Kurallar; kategori tahmini yok |
| Özet | Şablon |

Doğrulama (22 Aralık 2026): Ollama erişilemezken smoke testinde 0 hata; yapay zekâ kontrolleri beklenen "güvenli mod" uyarısını veriyor.

## Model seçimi: 3B mi 7B mi?

Ölçüm (`eval/model_compare.py`, RTX 4060 8 GB):

| Model | Ekran kartı belleği | Hız | Asistan doğru | "Bilmiyorum" isabeti | Cevap medyanı | Filtreyi tek başına yazma | Denetimden geçen özet |
|---|---|---|---|---|---|---|---|
| qwen2.5:3b | 2,2 GB | 95 token/sn | %85 (34/40) | %100 (10/10) | 0,6 sn | 0/20 | 6/8 |
| qwen2.5:7b | 4,7 GB | 49 token/sn | **%95 (38/40)** | %100 (10/10) | 1,1 sn | 0/20 | 6/8 |

**Karar (25 Aralık 2026):** Varsayılan 3B kalır, çünkü ekran kartı olmayan veya küçük olan bilgisayarda da çalışması gerekir. 8 GB ekran kartı olan sunucuda **7B önerilir**: 40 sorudan 34 yerine 38'ini doğru cevapladı, kapsam dışı 10 sorunun hepsinde yine "bilmiyorum" dedi, cevap süresi 1,1 saniyede kaldı. Set 50 soruluk olduğu için fark kesin bir oran değil, yön gösterir. Geçmek için `ollama pull qwen2.5:7b`, `.env` içine `LLM_MODEL=qwen2.5:7b`, sonra `docker compose up -d rag`.

3B'nin zayıf yanı bilinen soruya da "bilmiyorum" demesi (6/40): arama doğru makaleyi buluyor (model olmadan 39/40), model cevap yazmaktan çekiniyor. İki model de filtreyi tek başına yazamadı; bu yüzden cümleden filtre kurallara dayanır.

## Ölçümü tekrarlamak

```powershell
docker compose exec rag python eval/run_all.py
docker compose exec rag python eval/calibrate.py
docker compose exec rag python eval/ask_load.py
docker compose exec rag python eval/model_compare.py qwen2.5:3b qwen2.5:7b
```

`run_all.py` raporu konteynerin içine yazar; repoya almak için: `docker compose cp rag:/app/eval/DEGERLENDIRME.md rag-service/eval/DEGERLENDIRME.md`
