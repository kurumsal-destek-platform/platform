# Asistan, belge ve anlamsal arama: arayüz entegrasyonu

Arayüzün bağlanacağı uçların sözleşmesi. Arayüz RAG servisine doğrudan bağlanmaz; bütün istekler .NET API'sine gider. Canlı şema geliştirme ortamında `http://localhost:5235/swagger` adresindedir. Örnekler demo verisiyle çalışan sistemden alınmıştır.

**Bugünkü ekranlar değişiklik yapılmadan çalışmaya devam eder.** `/api/assistant/ask` eski alanları (`answered`, `answer`, `message`, `reason`, `sources[].source_id`, `sources[].title`) aynı adla döndürür; aşağıdakilerin tamamı ek alan ya da yeni uçtur.

## Yetki ve firma

- Bütün uçlar oturum ister (`Authorization: Bearer …` ya da oturum çerezi + CSRF başlığı, bkz. [OTURUM.md](OTURUM.md)).
- **Firma kimliği gönderilmez.** API firmayı oturumdan alır; gövdeye yazılan bir firma kimliği dikkate alınmaz.
- Rol farkları sunucuda uygulanır. Arayüz yalnızca düğmeyi gizler, güvenliği üstlenmez.

| Uç | Çalışan | Destek | Yönetici / Admin |
|---|---|---|---|
| `POST /api/assistant/ask` | Herkese açık makale ve belgeler | + destek ekibine açık içerik ve çözülmüş talepler | Destek ile aynı |
| `/api/assistant/conversations…` | Yalnızca kendi sohbetleri | Yalnızca kendi | Yalnızca kendi |
| `GET /api/assistant/quality` | 403 | 403 | ✓ |
| `GET /api/kb/documents…` | 403 | ✓ | ✓ |
| `POST / PUT / DELETE /api/kb/documents…` | 403 | 403 | ✓ |
| `POST /api/tickets/search/semantic` | Yalnızca kendi talepleri | Firmanın tüm talepleri | Firmanın tüm talepleri |
| `GET /api/problems/candidates` | 403 | ✓ | ✓ |

## 1. Soru sorma: `POST /api/assistant/ask`

```ts
interface AskRequest {
  question: string;                 // en çok 500 karakter kaydedilir
  conversationId?: string;          // önceki cevaptaki conversationId; gönderilirse geçmişi sunucu tutar
  history?: { question: string; answer: string }[]; // eski yöntem; conversationId varsa yok sayılır
}

type Outcome = "answered" | "insufficient" | "no_source" | "conflict" | "blocked" | "error";

interface AskResponse {
  answered: boolean;
  outcome: Outcome;
  reason?: string | null;
  answer?: string;                  // answered = true ise
  message?: string;                 // answered = false ise gösterilecek metin
  sources: Source[];                // yalnızca cevabın dayandığı kaynaklar
  citations: { sentence: string; sources: number[] }[]; // sources[].number değerleri
  related_sources?: Source[];       // cevap yokken "bunlar yakın olabilir" listesi
  conversationId: string;
  queryId?: string;
  followup?: boolean;               // takip sorusu olarak yorumlandı
  original_question?: string;       // kullanıcının yazdığı
  question_used?: string;           // aramada kullanılan (takip sorusu tamamlanmış hâli)
  mode?: "hybrid" | "keyword" | "fallback";
  answer_mode?: "generated" | "quote" | "extract" | "conflict";
  generated?: boolean;              // false: metin kaynaktan aynen alındı
  degraded?: boolean;               // bir bileşen kapalı; sonuç daha sınırlı
  best_score?: number;
  cached?: boolean;
  timings?: Record<string, number>; // ms; geliştirme içindir, gösterilmesi gerekmez
}

interface Source {
  source_id: string;
  number?: number;                  // cevaptaki [1], [2] işaretinin karşılığı
  title: string;
  source_type: "article" | "document" | "ticket";
  excerpt?: string;                 // dayanılan metin parçası
  score?: number;
  section?: string | null;          // "Üst başlık > Alt başlık"
  page?: number | null;             // yalnızca PDF
  document_id?: string | null;
  document_name?: string | null;
  ticket_id?: string | null;
  updated_at?: string | null;
}
```

### Hangi durumda ne gösterilmeli?

| `outcome` | Anlamı | Önerilen görünüm |
|---|---|---|
| `answered` | Kaynaklı cevap var | `answer` + altında `sources` |
| `conflict` | Kaynaklar birbiriyle çelişiyor; iki bilgi de `answer` içinde | Uyarı rengi + iki kaynak. Sistem hangisinin doğru olduğunu seçmez |
| `insufficient` | Konuyla ilgili kaynak var ama sorunun cevabı yok | `message` + `related_sources` + "Talep aç" |
| `no_source` | İlgili kaynak yok | `message` + "Talep aç" |
| `blocked` | Güvenlik kuralı isteği reddetti | `message`; yeniden dene düğmesi gösterilmez |
| `error` | Teknik sorun, bilgi eksikliği değil | `message` + "Yeniden dene" |

`outcome` HTTP 200 ile gelir. `degraded: true` ise küçük bir "sınırlı mod" notu yeterlidir.

### Kaynağa gitme

| `source_type` | Hedef |
|---|---|
| `article`, `document` | `GET /api/kb/articles/{source_id}` (belge bölümü de bir makaledir) |
| `ticket` | `GET /api/tickets/{ticket_id}`; çalışana bu tür kaynak hiç dönmez |

"İşe yaradı" geri bildirimi değişmedi: `POST /api/kb/feedback`. `articleId` yalnızca `source_type` `ticket` **değilse** gönderilmelidir.

### Örnek: cevap var

İstek: `{ "question": "VPN bağlanmıyor ne yapmalıyım?" }` (uzun metinler kısaltıldı)

```json
{
  "answered": true,
  "outcome": "answered",
  "reason": null,
  "answer": "1) İnternet bağlantınızın çalıştığını bir web sitesi açarak kontrol edin.\n…",
  "sources": [
    {
      "source_id": "9a9647d2-91da-48a5-b19e-eecba3e336ae",
      "title": "VPN bağlanmıyor",
      "excerpt": "VPN bağlanmıyor\nVPN istemcisi (Anka Connect) bağlanmıyorsa sırayla şunları deneyin:\n1) İnt…",
      "score": 0.764,
      "number": 1,
      "source_type": "article",
      "section": null,
      "page": null,
      "document_id": null,
      "document_name": null,
      "ticket_id": null,
      "updated_at": "2026-09-16T12:45:21.132401+00:00"
    }
  ],
  "citations": [
    {
      "sentence": "1) İnternet bağlantınızın çalıştığını bir web sitesi açarak kontrol edin.",
      "sources": [1]
    }
  ],
  "answer_mode": "generated",
  "generated": true,
  "followup": false,
  "original_question": "VPN bağlanmıyor ne yapmalıyım?",
  "mode": "hybrid",
  "best_score": 0.764,
  "degraded": false,
  "conversationId": "66f4006c-2643-4519-a441-5805eb758b94",
  "queryId": "2ed87b4f-cdf9-4401-bfc0-8957c0513ed0"
}
```

### Örnek: ilgili kaynak var, cevap yok

```json
{
  "answered": false,
  "message": "Bu konuda bilgim yok, ticket açabilirsiniz.",
  "sources": [],
  "citations": [],
  "outcome": "insufficient",
  "reason": "llm_no_info",
  "related_sources": [
    {
      "source_id": "30eed45d-fbbd-46e6-b978-e91308aa5173",
      "title": "Kartlı giriş ve otopark kartı",
      "excerpt": "Kartlı giriş ve otopark kartı\nBina giriş kartınız çalışmıyor…",
      "score": 0.503,
      "number": null,
      "source_type": "article",
      "section": "Bina giriş kartınız çalışmıyorsa veya kaybettiyseniz",
      "page": null,
      "document_id": null,
      "document_name": null,
      "ticket_id": null,
      "updated_at": "2026-09-16T12:45:21.132401+00:00"
    }
  ],
  "followup": false,
  "original_question": "Araç kiralama nasıl yapılır?",
  "mode": "hybrid",
  "best_score": 0.503,
  "degraded": false,
  "conversationId": "6bc57e69-b2c5-4229-8de0-e2cdbe01be33",
  "queryId": "92d45a9f-a9b8-4c05-8e95-e9a8b038fcda"
}
```

## 2. Sohbet geçmişi

İlk soru `conversationId` olmadan gönderilir; dönen değer sonraki sorularda kullanılır. Yeni sohbet için alan boş bırakılır.

| Uç | Sonuç |
|---|---|
| `GET /api/assistant/conversations?take=30` | `[{ id, title, questionCount, startedAt, lastAt }]`, en yenisi başta |
| `GET /api/assistant/conversations/{id}` | `{ id, messages: [{ queryId, question, answer, answered, outcome, createdAt, sources }] }` |
| `DELETE /api/assistant/conversations/{id}` | 204 |

Başka birinin sohbeti 404 döner. Geçmişteki `sources` kısa listedir (`excerpt` içermez). Kayıtlar firmanın saklama politikasına göre silinir.

## 3. Belgeler: `/api/kb/documents`

`POST` (yeni) ve `PUT /{id}` (yeni sürüm) `multipart/form-data` alır:

| Alan | Zorunlu | Değer |
|---|---|---|
| `file` | evet | `.pdf .docx .txt .md .markdown .html .htm`, en çok 20 MB |
| `category` | hayır | Boşsa "Diğer" |
| `accessScope` | hayır | `everyone` (varsayılan) ya da `support` |
| `publish` | hayır | Varsayılan `true` |

| Uç | Sonuç |
|---|---|
| `GET ?status=ready\|failed` | `Document[]` |
| `GET /{id}` | `{ document, sections: [{ articleId, title, section, page, published, version, characters }] }` |
| `POST` | `{ document, added, skippedDuplicates, truncated }` |
| `PUT /{id}` | `{ document, added, updated, unchanged, removed, truncated }` |
| `DELETE /{id}` | 204; bölümleri arşive gider |

`Document`: `id, fileName, size, pages, sectionCount, status, error, category, accessScope, published, version, createdAt, updatedAt, createdBy`.

`truncated > 0` ise belge bölüm sınırını aşmış, o kadar bölüm alınmamıştır; kullanıcıya söylenmelidir. Yükleme bittiğinde indeksleme arka planda sürer: yeni belge asistanda birkaç saniye sonra görünür.

Yükleme cevabı:

```json
{
  "document": {
    "id": "a425d8c7-927d-4571-9bbc-aaaebd2934d5",
    "fileName": "ornek-yonerge.md",
    "size": 140,
    "pages": null,
    "sectionCount": 1,
    "status": "ready",
    "error": null,
    "category": "Diğer",
    "accessScope": "everyone",
    "published": true,
    "version": 1,
    "createdAt": "2026-12-25T13:28:58.148502Z",
    "updatedAt": "2026-12-25T13:28:58.148502Z",
    "createdBy": "Zeynep Kaya"
  },
  "added": 1,
  "skippedDuplicates": 0,
  "truncated": 0
}
```

Aynı dosya yeniden yüklenirse (409):

```json
{
  "message": "Bu dosya zaten yüklü: ornek-yonerge.md",
  "code": "duplicate_document",
  "documentId": "a425d8c7-927d-4571-9bbc-aaaebd2934d5"
}
```

## 4. Anlamsal talep araması: `POST /api/tickets/search/semantic`

```ts
interface TicketSemanticSearchRequest {
  query: string;            // 3–300 karakter
  status?: string[]; category?: string[]; priority?: string[];
  from?: string; to?: string;   // ISO tarih; to dahil değildir
  resolvedOnly?: boolean;   // yalnızca çözüm notu olanlar
  limit?: number;           // 1–50, varsayılan 20
}
```

Cümledeki tarih, durum ve öncelik ifadeleri kendiliğinden süzgece çevrilir ("geçen ay çözülen…"). Uygulanan süzgeç cevapta `filters` alanındadır ve ekranda gösterilmelidir; açıkça gönderilen süzgeç cümledekinin yerine geçer. `mode: "keyword"` yapay zekâ servisinin kapalı olduğunu gösterir. İlgisiz aramada `results` boş döner; bu hata değildir.

İstek: `{ "query": "çözülen VPN bağlantı sorunları", "limit": 1 }`

```json
{
  "query": "çözülen VPN bağlantı sorunları",
  "mode": "semantic",
  "total": 1,
  "tookMs": 481,
  "filters": {
    "status": [
      "resolved",
      "closed"
    ],
    "category": null,
    "priority": null,
    "from": null,
    "to": null,
    "resolvedOnly": false,
    "dateLabel": null
  },
  "results": [
    {
      "id": "adf954ec-b98b-402a-bf38-615f8026a3ef",
      "title": "Evden VPN çalışmıyor",
      "status": "resolved",
      "priority": "Medium",
      "category": "Ağ/VPN",
      "createdAt": "2026-12-16T07:39:57.132401Z",
      "resolvedAt": "2026-12-16T09:53:09.132401Z",
      "snippet": "Evden bağlanamıyorum, ofiste sorun yok.",
      "resolution": "Ev modemindeki VPN engelleme ayarı kapatıldı, bağlantı sağlandı.",
      "reporterName": "Ece Tunç",
      "problemId": null,
      "score": 0.809,
      "similarity": 0.633,
      "matchedCodes": []
    }
  ]
}
```

## 5. Tekrarlayan sorunlar: `GET /api/problems/candidates?days=30`

Mevcut alanlar değişmedi. Eklenenler:

| Alan | Anlamı |
|---|---|
| `weekly` | Son 8 haftanın talep sayıları, eskiden yeniye; son eleman son 7 gündür. Küçük çubuk grafik için uygundur |
| `spike` | Son haftanın önceki haftaların ortalamasına oranı; en az 2 kat ve en az 3 talep yoksa `null` |
| `evidence.errorCodes` | `[{ code, count }]` |
| `evidence.commonTerms` | Başlıkların en az yarısında geçen kelimeler |
| `evidence.resolved` | Kümedeki çözülmüş talep sayısı |

Yeni alanların örneği (diğer alanlar kısaltıldı):

```json
{
  "title": "VPN sürekli kopuyor",
  "count": 6,
  "weekly": [0, 0, 0, 0, 0, 1, 2, 3],
  "spike": 2,
  "evidence": {
    "errorCodes": [],
    "commonTerms": [
      "vpn",
      "bağlantısı",
      "düşüyor"
    ],
    "resolved": 4
  }
}
```

## 6. Cevap kalitesi: `GET /api/assistant/quality?days=30`

Yöneticiye özeldir; kişi adı ve soru metni içermez.

```json
{
  "days": 30,
  "total": 2,
  "outcomes": [
    {
      "outcome": "answered",
      "count": 1
    },
    {
      "outcome": "insufficient",
      "count": 1
    }
  ],
  "latency": {
    "averageMs": 3756,
    "p95Ms": 5953
  },
  "feedback": {
    "solved": 27,
    "notSolved": 0
  }
}
```

`outcomes` altı durumun hepsini içerir; örnekte ilk ikisi gösterildi.

## Hata kodları

Hata gövdesi `{ message, code? }` biçimindedir. `message` kullanıcıya gösterilebilir; karar vermek için `code` kullanılmalıdır.

| HTTP | `code` | Nerede | Ne yapılmalı |
|---|---|---|---|
| 400 | – | Hepsi | `message` gösterilir (uzunluk, uzantı, süzgeç) |
| 401 | – | Hepsi | Oturum yenilenir |
| 403 | – | Rol yetmiyor | `message` gösterilir |
| 404 | `conversation_not_found` | `ask` | `conversationId` bırakılıp yeni sohbet açılır |
| 404 | – | Belge, sohbet | Kayıt yok ya da erişilemiyor (ikisi bilerek ayrılmaz) |
| 409 | `duplicate_document` | Belge yükleme | Dosya zaten var; `documentId` varsa oraya bağlantı verilir |
| 422 | `document_unreadable` | Belge yükleme | Dosya bozuk, şifreli ya da taranmış. `POST`'ta kayıt `failed` olarak listede kalır |
| 429 | – | Hepsi | Kullanıcı başına dakikalık istek sınırı |
| 503 | `reader_unavailable` | Belge yükleme | Okuma servisi kapalı; sonra yeniden denenir, kayıt oluşmaz |

Asistanda teknik arıza HTTP hatası değil, `outcome: "error"` ile döner.
