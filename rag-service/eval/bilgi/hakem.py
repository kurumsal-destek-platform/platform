"""Bağımsız hakem: kayıtlı cevapları, cevabı yazandan farklı ve daha büyük bir modele (qwen2.5:7b) puanlatır.

    python eval/bilgi/hakem.py taban.json yeni.json      # olcum.py --cikti ile yazılmış dosyalar
Yalnızca cevap verilen sorular puanlanır; ikisi de 0-2 (0: hayır, 1: kısmen, 2: evet), rapora 0-1 olarak yazılır.
Hakem de bir dil modelidir: sonuç kesin doğruluk değil, kelime tabanlı ölçüte ikinci bir görüştür.
Sınama: kaynaktan birebir alınmış 20 satıra ortalama 0,70 dayanak verdi (olması gereken 1,0), yanlış kaynağa 0,0.
"""

import json
import logging
import statistics
import sys

import httpx
import olcum

import main

MODEL = "qwen2.5:7b"
SISTEM = (
    "Sen bir değerlendiricisin. Soru, kaynak metinler ve bir cevap verilecek. İki puan ver (0, 1 ya da 2). "
    "'dayanak': cevaptaki bilgilerin tamamı kaynaklarda yazıyorsa 2, bir kısmı yazıyorsa 1, yazmıyorsa 0. "
    "'ilgi': cevap sorulan şeyi doğrudan karşılıyorsa 2, kısmen 1, karşılamıyorsa 0. JSON döndür."
)
SEMA = {"type": "object", "properties": {k: {"type": "integer", "enum": [0, 1, 2]} for k in ("dayanak", "ilgi")}, "required": ["dayanak", "ilgi"]}


def puanla(soru, kaynaklar, cevap):
    metin = "\n\n".join(olcum.METIN.get(k, "") for k in kaynaklar)
    r = httpx.post(f"{main.OLLAMA_URL}/api/chat", timeout=120, json={
        "model": MODEL, "stream": False, "format": SEMA, "options": {"temperature": 0, "num_ctx": 4096, "num_predict": 40},
        "messages": [{"role": "system", "content": SISTEM}, {"role": "user", "content": f"SORU: {soru}\n\nKAYNAKLAR:\n{metin}\n\nCEVAP:\n{cevap}"}],
    })  # fmt: skip
    return json.loads(r.json()["message"]["content"])


if __name__ == "__main__":
    logging.disable(logging.WARNING)
    for dosya in sys.argv[1:]:
        with open(dosya, encoding="utf-8") as f:
            kayit = json.load(f)["kayit"]
        ilk = {r["q"]["no"]: r for r in reversed(kayit)}.values()  # her sorunun ilk tekrarı
        p = []
        for r in sorted(ilk, key=lambda r: r["q"]["no"]):
            c = r["cevap"]
            if c["answered"] and c["cevap"]:
                q = r["q"]
                p.append((q["bolum"], puanla(q["soru"] if not q["gecmis"] else f"{q['gecmis'][0]} / {q['soru']}", c["kaynak"], c["cevap"])))
        for b in ("hepsi", "gelistirme", "test"):
            x = [v for k, v in p if b in ("hepsi", k)]
            print(f"{dosya} {b}: {len(x)} cevap · dayanak {statistics.mean(v['dayanak'] for v in x) / 2:.3f} · ilgi {statistics.mean(v['ilgi'] for v in x) / 2:.3f}")
