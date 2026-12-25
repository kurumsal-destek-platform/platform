# ADR-0011: Asistan cevabını cümle düzeyinde kaynakla denetlemek

**Durum:** Kabul · **Tarih:** 2026-12-25

## Bağlam
Küçük bir yerel dil modeli (3B) doğru kaynağı okusa bile yanlış sayı yazabiliyor, kaynağı karıştırabiliyor ya da cevap metinde varken "bilgim yok" diyebiliyor. Aramayı iyileştirmek bu hataları gidermez.

## Karar
Modelin yazdığı metin son söz değildir. Her cümle kaynaklarla kelime, sayı, adres ve kod düzeyinde karşılaştırılır; dayanağı olmayan cümle atılır. Model cevap bulamazsa metin üretmesi değil, numaralı kaynak satırlarından seçmesi istenir. Çelişen kaynaklarda model seçim yapmaz, iki bilgi de gösterilir.

## Değerlendirilen alternatifler
| Seçenek | Neden seçilmedi |
|---|---|
| Çapraz kodlayıcıyla yeniden sıralama | Ollama bu ucu sunmuyor; ikinci model sunucusu ekran kartı belleğini dil modeliyle paylaşır. Arama zaten doğru kaynağı buluyordu |
| Cevabı ikinci bir modele denetletmek | Süreyi ikiye katlar; denetçi de yanılabilir ve kararı açıklanamaz |
| Yalnızca daha büyük model | Donanım gereği artar; dayanaksız cümle riski azalır ama bitmez |

## Sonuçlar
- Denetim açıklanabilir, milisaniyeler sürer ve birim testiyle doğrulanabilir.
- Bedel: kaynağı çok farklı kelimelerle anlatan doğru cümle de atılabilir; bu durumda kaynak satırı aynen gösterilir.
- Ölçümler: [RAG-RAPORU.md](../RAG-RAPORU.md).
