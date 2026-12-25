"""Arama bileşenlerinin tek tek katkısı, eşik ve parça boyutu seçimi (dil modeli kullanılmaz).

    python eval/bilgi/ablasyon.py            # önce: olcum.py --yukle
Seçimler yalnızca geliştirme sorularına bakılarak yapılır; test sütunu sonradan okunur.
"""

import logging
import statistics

import numpy as np
import olcum  # servis kodunun yolunu da ekler
import sorular

import main
import retrieval

logging.disable(logging.WARNING)
QS = [q for q in sorular.SORULAR if q["firma"] == "DELTA" and not q["calisan"] and not q["gecmis"]]
T = olcum.uid("DELTA")


def kaynaklar(boy: int):
    retrieval.CHUNK_CHARS = boy
    main.sync_tenant(T, force=True)
    st = main.state(T)
    ids = list(st.meta)
    with main.tenant_db(T) as c:
        emb = dict(c.execute("SELECT id, embedding::text FROM rag_chunks WHERE tenant_id=%s", (T,)).fetchall())
    return st, ids, np.array([np.fromstring(emb[i][1:-1], sep=",") for i in ids])


VEK = {}


def vektor(q):
    if q not in VEK:
        VEK[q] = main.embed([q])[0]
    return VEK[q]


def sirala(yontem, st, ids, M, q, agirlik=None):
    """Kaynak sırası (en iyi önce) ve en iyi sonucun güvenilir olup olmadığı."""
    soru = q["soru"]
    duz = st.kw.correct(soru) if yontem == "tam" else None
    bicim = [x for x in (soru, duz) if x] + (main.split_question(soru) if yontem == "tam" else [])
    v = np.max([M @ vektor(b) for b in bicim], axis=0)
    vec = dict(zip(ids, map(float, v)))
    kw = {}
    for b in [x for x in (soru, duz) if x]:
        for k, x in st.kw.search(b).items():
            kw[k] = max(kw.get(k, (0, 0)), x, key=lambda y: y[1])
    if yontem == "anlam":
        s = sorted(ids, key=lambda i: -vec[i])
    elif yontem == "kelime":
        s = sorted(kw, key=lambda i: -kw[i][0])
    elif yontem == "eski":
        s = [r["id"] for r in retrieval.fuse(vec, kw, main.SCORE_THRESHOLD)]
    else:
        f = retrieval.rrf([sorted(ids, key=lambda i: -(M[ids.index(i)] @ vektor(b)))[:20] for b in bicim] + [sorted(kw, key=lambda i: -kw[i][0])[:20]])
        s = sorted(f, key=lambda i: -f[i])
        if yontem in ("rrf+sıralama", "tam"):
            aday = [{"id": i, "vec": vec[i], "kw": kw.get(i, (0, 0))[1], "bm25": kw.get(i, (0, 0))[0], "text": st.meta[i]["content"],
                     "title": st.meta[i]["title"], "source_type": st.meta[i]["source_type"]} for i in s[:30]]  # fmt: skip
            r = retrieval.rerank(aday, retrieval.codes(soru), set(retrieval.tokens(duz or soru)), ESIK, agirlik)
            return [olcum.ANAHTAR[st.meta[c["id"]]["article_id"]] for c in r], r[0]["confident"]
    return [olcum.ANAHTAR[st.meta[i]["article_id"]] for i in s], None


def olc(yontem, veri, bolum, agirlik=None):
    mrr, r1, r5 = [], [], []
    for q in QS:
        if q["bolum"] != bolum or not q["kaynak"]:
            continue
        s = list(dict.fromkeys(sirala(yontem, *veri, q, agirlik)[0]))
        d = set(q["kaynak"])
        ilk = next((i for i, x in enumerate(s, 1) if x in d), None)
        mrr.append(1 / ilk if ilk else 0)
        hepsi = olcum.gerekli_mi(q)
        r1.append(float(s[0] in d) if s else 0.0)
        r5.append(len(d & set(s[:5])) / len(d) if hepsi else float(bool(d & set(s[:5]))))
    return f"ilk sıra {statistics.mean(r1):.3f} · Recall@5 {statistics.mean(r5):.3f} · MRR {statistics.mean(mrr):.3f}"


ESIK = main.SCORE_THRESHOLD
if __name__ == "__main__":
    varsayilan = retrieval.CHUNK_CHARS
    print("== Parça boyutu (tam yöntem)")
    for boy in (300, 700, 1000, varsayilan):
        veri = kaynaklar(boy)
        print(f"{boy:>5} karakter, {len(veri[1])} parça | geliştirme {olc('tam', veri, 'gelistirme')} | test {olc('tam', veri, 'test')}")
    print("== Bileşenler")
    for y in ("kelime", "anlam", "eski", "rrf", "rrf+sıralama", "tam"):
        print(f"{y:<13} | geliştirme {olc(y, veri, 'gelistirme')} | test {olc(y, veri, 'test')}")
    print("== Ağırlıklar (geliştirme)")
    for k in (0.05, 0.10, 0.15, 0.20, 0.30):
        for t in (0.0, 0.05, 0.10):
            print(f"kelime {k:.2f} başlık {t:.2f} | {olc('tam', veri, 'gelistirme', retrieval.Weights(keyword=k, title=t))}")
    print("== Eşik: kaynağı olan soruda güvenilir sonuç / hiç kaynağı olmayan soruda red")
    for e in (0.35, 0.40, 0.45, 0.50, 0.55, 0.60):
        ESIK = e
        satir = []
        for b in ("gelistirme", "test"):
            var = [sirala("tam", *veri, q)[1] for q in QS if q["bolum"] == b and q["kaynak"]]
            yok = [not sirala("tam", *veri, q)[1] for q in QS if q["bolum"] == b and q["sonuc"] == "no_source"]
            satir.append(f"{b}: {sum(var)}/{len(var)} , {sum(yok)}/{len(yok)}")
        print(e, "|", " | ".join(satir))
