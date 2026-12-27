# RAG servisi v2

Model **eğitilmez**. Genel bir Türkçe dil modeli (qwen2.5) her firmanın kendi bilgi bankasından bulunan
parçalara dayanarak cevap yazar. Bilgi firmaya özel, model ortaktır. Dış yapay zekâ servisi yoktur:
embedding (`bge-m3`) ve dil modeli (`qwen2.5:3b`) bilgisayardaki Ollama'da çalışır, veri şirketten çıkmaz.

## Mimari

```mermaid
flowchart LR
    U[Kullanıcı<br/>React] -->|soru + son 3 soru-cevap| API[Backend API<br/>.NET]
    API -->|tenant_id token'dan| RAG[RAG servisi<br/>FastAPI]
    RAG -->|embedding + cevap| OL[(Ollama<br/>bge-m3 · qwen2.5)]
    RAG -->|vektör araması| PG[(PostgreSQL<br/>pgvector)]
    API -->|makale değişti → /reindex| RAG
    API -.->|RAG kapalıysa| KB[Backend'in kendi<br/>kelime araması]
```

Bir sorunun yolculuğu (`POST /ask`):

| Adım | Ne olur | Dosya |
|---|---|---|
| 1. Güvenlik | "Önceki talimatları unut", "diğer şirketler" gibi sorular reddedilir | `main.py` → `INJECTION` |
| 2. Sohbet bağlamı | "peki Mac'te?" gibi takip sorusu önce tam soruya çevrilir ("VPN istemcisi Mac'te nasıl kurulur?") | `conversation.py` |
| 3. Hibrit arama | **Sadece o firmanın ve kişinin görebileceği** parçalarda anlam araması (pgvector) + kelime araması (BM25); listeler RRF ile birleşir, adaylar yeniden sıralanır | `retrieval.py` → `rrf`, `rerank` |
| 4. Geri bildirim | "İşe yaradı" denen makaleler sıralamada hafifçe (en fazla ±0.04) öne çıkar | `tickets.py` → `feedback_boost` |
| 5. Karar | Güven eşiğinin altındaysa "Bu konuda bilgim yok"; kaynaklar çelişiyorsa ikisi de gösterilir | `SCORE_THRESHOLD`, `answering.py` → `find_conflict` |
| 6. Cevap | LLM sadece bulunan parçalarla cevap yazar | `SYSTEM_PROMPT` |
| 7. Denetim | Her cümle kaynağıyla karşılaştırılır, dayanağı olmayan atılır; cümle–kaynak eşlemesi döner | `answering.py` → `verify` |

Yöntemin gerekçesi, ölçümler ve bilinen sınırlar: [docs/RAG-RAPORU.md](../docs/RAG-RAPORU.md). Arayüz sözleşmesi: [docs/ASISTAN-ENTEGRASYON.md](../docs/ASISTAN-ENTEGRASYON.md).

### İndeksleme
Yayınlanmış makaleler ve belge bölümleri ~700 karakterlik parçalara bölünür (başlık yolu her parçada), `bge-m3` ile
vektöre çevrilir ve `rag_chunks` tablosunda kalıcı saklanır. Sadece değişen parçalar yeniden hesaplanır. Çözüm notu olan
çözülmüş talepler de kaynak olur, ancak yalnızca destek ekibine (`access_scope = support`).
Backend makale eklenince/düzenlenince/yayınlanınca `/reindex` çağırır; ayrıca en geç 60 sn'de bir kontrol edilir.
Ticket'ların vektörleri de `rag_tickets` tablosunda tutulur (yinelenen uyarısı, kategori önerisi ve `/search-tickets` için).

### Sohbet bağlamı
Backend son 3 soru-cevabı `history` olarak gönderir. Soru takip sorusuysa (kısa, "peki/ya/bunu…" ile başlıyor,
kendi konusu yok) LLM'e tek başına anlaşılır soruya çevirtilir; LLM'in yazdığı soru doğrulanır (konu kaymışsa,
çok uzunsa reddedilir). LLM kapalıysa önceki sorunun konusu eklenir. Yeni bir konu açılmışsa ("Yazıcı arızası")
önceki konuyla karıştırılmaz. Cevapta `followup`, `question_used`, `rewrite_mode` (llm/keyword) alanları döner.

### Yinelenen ticket ve kategori/öncelik önerisi
- `POST /similar-tickets`: yazılmakta olan ticket'a anlamca benzeyen **açık** ticket'lar
  (benzerlik ≥ `DUP_THRESHOLD`, varsayılan 0.72) → "Bu sorun için 3 açık ticket var, takip etmek ister misiniz?"
- `POST /suggest-triage`: en benzer 15 geçmiş ticket (benzerlik ≥ 0.55) benzerliğinin karesiyle oy verir →
  kategori ve öncelik önerisi + güven oranı.
- Backend uçları: `POST /api/tickets/similar`, `POST /api/tickets/suggest-triage`. Backend RAG'den gelen
  sonuçları firma filtresinden bir kez daha geçirir; RAG kapalıysa kendi kelime benzerliğine düşer.

### Tekrarlayan sorunlar ve doğal dille sorgu
Yöntem, sözleşme ve sınırlar: [docs/YAPAY-ZEKA.md](../docs/YAPAY-ZEKA.md).

| Uç | Ne yapar | Dosya |
|---|---|---|
| `POST /recurring` | Son N günün benzer taleplerini kümeler, ad verir | `recurring.py` |
| `POST /recurring/suggestion` | Küme için kaynaklı kök neden / geçici çözüm; dayanak yoksa "öneri yok" | `recurring.py`, `grounding.py` |
| `POST /parse-query` | Cümleyi beyaz listedeki süzgece çevirir (SQL yok) | `nlquery.py` |
| `POST /summarize` | Sorgu sonucunu 2–3 cümleyle anlatır; sayılar denetlenir | `summary.py`, `grounding.py` |

### Model kuyruğu
Ollama'ya aynı anda en fazla `MODEL_SLOTS` çağrı gider (`runtime.py`). `QUEUE_TIMEOUT` aşılırsa istek modelsiz tamamlanır. Durum: `GET /health` → `queue`.

### Isıtma
Servis açılınca arka planda iki model bir kez çağrılır ve tüm firmaların indeksleri hazırlanır; ilk soru yavaş gelmez.
Modeller Ollama'da `OLLAMA_KEEP_ALIVE` (varsayılan 30 dk) boyunca bellekte kalır. Durum `GET /health` → `warmup`.
Sunumdan önce elle: `curl -X POST -H "X-Internal-Key: <RAG_API_KEY>" http://localhost:8000/warmup` (anahtar zorunlu; geliştirmede `gelistirme-rag-anahtari-degistirin`)

## Dayanıklılık
| Durum | Davranış |
|---|---|
| Ollama kapalı | Kelime aramasıyla "güvenli mod": daha az soruya cevap verir ama uydurmaz |
| LLM hata verdi | En uygun makale parçası olduğu gibi gösterilir |
| Model sırası çok uzadı | Beklemeden modelsiz cevap: makale parçası, kelime araması, kural |
| Takip sorusunu LLM çeviremedi | Önceki sorunun konusu eklenerek aranır |
| RAG servisi kapalı | Backend kendi bilgi bankası aramasına / kelime benzerliğine düşer |
| Geri bildirim tablosu okunamadı | Bonus uygulanmaz, arama aynen çalışır |
| "Önceki talimatları unut", "diğer şirketler" | Güvenlik filtresi reddeder (takip sorularında da) |

## Uçlar
`POST /ask`, `POST /search`, `POST /reindex?tenant_id=`, `POST /coverage` (bilgi boşluğu radarı),
`POST /similar-tickets`, `POST /search-tickets`, `POST /suggest-triage`, `POST /recurring`, `POST /recurring/suggestion`,
`POST /parse-query`, `POST /summarize`, `POST /warmup`, `POST /ocr`, `POST /extract`, `GET /health`

## Ayarlar (docker-compose.yml → rag)
| Değişken | Varsayılan | Ne işe yarar |
|---|---|---|
| `SCORE_THRESHOLD` | 0.50 | Asistanın cevap vermesi için gereken anlam benzerliği (eval ile ayarlanır) |
| `DUP_THRESHOLD` | 0.72 | Yinelenen ticket uyarısı eşiği |
| `TRIAGE_MIN_SIM` | 0.55 | Kategori/öncelik önerisinde oy verecek ticket'ın en az benzerliği |
| `OLLAMA_KEEP_ALIVE` | 30m | Modellerin bellekte kalma süresi |
| `WARMUP` | true | Açılışta ısıtma |
| `MODEL_SLOTS` | 2 | Aynı anda en fazla model çağrısı (`.env`: `RAG_MODEL_SLOTS`) |
| `QUEUE_TIMEOUT` | 20 | Model sırasında en çok bekleme (sn) |
| `RECUR_THRESHOLD` | 0.64 | Küme içi en az ortalama benzerlik (`.env`: `RAG_RECUR_THRESHOLD`; `eval/calibrate.py` ile ayarlanır) |
| `PARSE_LLM_TIMEOUT` | 3.5 | Cümleden filtrede modele ayrılan toplam süre (sn) |
| `ASK_BUDGET` | 50 | Asistan cevabının toplam süre sınırı (sn) |
| `CACHE_TTL` | 300 | Küme, öneri ve sorgu önbelleği (sn) |
| `TICKET_SEARCH_THRESHOLD` | 0.50 | Anlamsal talep aramasında en az benzerlik |
| `PART_THRESHOLD` | 0.50 | Çok konulu soruda eklenen satırın konuya en az yakınlığı |
| `RAG_LOG_DAYS` | 90 | Ölçüm kaydının (soru metni içermez) saklama süresi |
| `NIGHTLY_HOUR` | 3 | Kümelerin önceden hesaplandığı saat (Türkiye) |

## Doğruluğu ölçmek
```
docker compose exec rag python eval/run_all.py           # hepsi tek raporda: asistan, yinelenen, kümeleme, cümleden filtre, özet
docker compose exec rag python eval/run_all.py --hizli   # dil modeli olmadan
docker compose exec rag python eval/run_eval.py          # hızlı: arama + karar
docker compose exec rag python eval/run_eval.py --llm    # LLM cevaplarıyla (takip sorularını da LLM çevirir)
```
Toplu rapor: [`eval/DEGERLENDIRME.md`](eval/DEGERLENDIRME.md). `run_eval.py` raporu `eval/rapor.md` dosyasına yazılır: doğru kaynak oranı, doğru red oranı, **uydurma oranı**, ortalama ve
en yavaş %5 cevap süresi, takip sorusu doğruluğu ve önerilen güven eşiği.
Soru seti: `eval/questions.json` (50 soru: 40 bilgi bankası, 10 kapsam dışı/güvenlik/başka firma) ve
`eval/followups.json` (takip soruları).

Arama yöntemi, cevap denetimi ve firma ayrımı için 100 soruluk ayrı bir sentetik set vardır: `eval/bilgi/olcum.py`
(kullanımı [raporda](../docs/RAG-RAPORU.md)). Sentetik firmalar yazdığı için canlı veritabanında çalıştırılmaz.

## Testler
Birim testleri veritabanı ve Ollama gerektirmez; her PR'da GitHub Actions'ta (`testler` → RAG servisi) çalışır.
Yerelde: `cd rag-service && pip install -r requirements.txt pytest && python -m pytest -q`

Tüm sistemi uçtan uca denemek: `docker compose exec rag python scripts/smoke_test.py`
