"""Bilgi erişimi ölçümü: sentetik iki firma üzerinde arama, cevap, kaynak ve süre ölçütleri.

    python eval/bilgi/olcum.py --yukle                      # sentetik firmaları veritabanına yazar
    python eval/bilgi/olcum.py --cikti /tmp/son.json        # ölçer (--tekrar 3: modelin oynaklığı için)
    python eval/bilgi/olcum.py --coklu --tekrar 3           # birden çok konulu 24 ek soru
    python eval/bilgi/olcum.py --sil                        # sentetik firmaları kaldırır

Yalnızca adı "[Sentetik]" ile başlayan iki firmaya yazar; diğer firmalara dokunmaz.
Aynı betik eski sürümle de çalışır: yeni alanlar yoksa ilgili ölçüt boş kalır.
"""

import argparse
import inspect
import json
import logging
import math
import os
import re
import statistics
import sys
import time
import uuid
from collections import defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.environ.get("RAG_KOD", os.path.join(HERE, "..", "..")), HERE]
import httpx
import korpus  # noqa: E402
import main  # noqa: E402
import sorular  # noqa: E402

NS = uuid.UUID("6f0c1b52-6a55-4a43-9b0c-0d2f6f3a7e11")
uid = lambda key: str(uuid.uuid5(NS, key))
FIRMA = {
    "DELTA": ("[Sentetik] Delta Enerji", korpus.DELTA, korpus.DELTA_TALEP),
    "YILDIZ": ("[Sentetik] Yıldız Tekstil", korpus.YILDIZ, korpus.YILDIZ_TALEP),
}
ANAHTAR = {uid(x[0]): x[0] for _, a, t in FIRMA.values() for x in [*a, *t]}
METIN = {x[0]: f"{x[1]}\n{x[3]}" for _, a, _ in FIRMA.values() for x in a}
METIN |= {x[0]: f"{x[1]}\n{x[2]}\n{x[4] or ''}" for _, _, t in FIRMA.values() for x in t}


def baglan():
    import psycopg

    return psycopg.connect(main.DATABASE_URL, autocommit=True)


def sil():
    with baglan() as c:
        for f in FIRMA:
            for sql in ('DELETE FROM "Articles" WHERE "TenantId"=%s', 'DELETE FROM "Tickets" WHERE "TenantId"=%s',
                        'DELETE FROM "Users" WHERE "TenantId"=%s', "DELETE FROM rag_chunks WHERE tenant_id=%s",
                        "DELETE FROM rag_tickets WHERE tenant_id=%s", "DELETE FROM rag_clusters WHERE tenant_id=%s",
                        "DELETE FROM rag_query_log WHERE tenant_id=%s", 'DELETE FROM "Tenants" WHERE "Id"=%s'):  # fmt: skip
                try:
                    c.execute(sql, (uid(f),))
                except Exception as e:  # noqa: BLE001  tablo eski sürümde olmayabilir
                    if "does not exist" not in str(e):
                        raise


def yukle():
    main.ensure_schema()
    sil()
    with baglan() as c:
        for f, (ad, makaleler, talepler) in FIRMA.items():
            t = uid(f)
            c.execute('INSERT INTO "Tenants" ("Id","Name") VALUES (%s,%s)', (t, ad))
            c.execute(
                'INSERT INTO "Users" ("Id","TenantId","Email","FullName","PasswordHash","Role","CreatedAt") '
                "VALUES (%s,%s,%s,'Sentetik Kullanıcı','','Employee',now())", (uid(f + "-k"), t, f"{f.lower()}@sentetik.example"),
            )  # fmt: skip
            for k, baslik, kat, metin in makaleler:
                c.execute(
                    'INSERT INTO "Articles" ("Id","TenantId","Title","Body","Category","Published","CreatedAt") VALUES (%s,%s,%s,%s,%s,true,now())',
                    (uid(k), t, baslik, metin.strip(), kat),
                )
            for k, baslik, acik, kat, cozum, gun in talepler:
                c.execute(
                    'INSERT INTO "Tickets" ("Id","TenantId","Title","Description","Category","Priority","Status","ReporterId","CreatedAt","ResolvedAt","ResolutionNote") '
                    "VALUES (%s,%s,%s,%s,%s,'Medium',%s,%s,now()-make_interval(days=>%s),CASE WHEN %s::text IS NULL THEN NULL ELSE now()-make_interval(days=>%s) END,%s)",
                    (uid(k), t, baslik, acik, kat, "resolved" if cozum else "open", uid(f + "-k"), gun, cozum, gun - 1, cozum),
                )  # fmt: skip


def cagir(fn, **kw):
    """Eski ve yeni sürümün ortak parametreleriyle çağırır."""
    ad = inspect.signature(fn).parameters
    return fn(**{k: v for k, v in kw.items() if k in ad})


def duz(s: str) -> str:
    return re.sub(r"\s+", " ", main.tokens.__globals__["tr_lower"](s))


def gecti(cevap: str, gerekli: list[str]) -> bool:
    c = duz(cevap)
    return all(any(duz(x) in c for x in g.split("/")) if "://" not in g else duz(g) in c for g in gerekli)


def gerekli_mi(q) -> bool:
    return q["tur"] in ("coklu", "celiski")  # bu türlerde bütün kaynaklar gerekir; diğerlerinde biri yeter


def onbellek_bosalt():
    """Süre ve cevap önbellekten gelmesin: her soru ilk kez soruluyormuş gibi ölçülür."""
    for ad in ("_answer_cache", "_embed_cache"):
        if hasattr(main, ad):
            getattr(main, ad).clear()


def arama_olc(q) -> dict | None:
    if not q["kaynak"] or q["gecmis"]:
        return None
    onbellek_bosalt()
    t0 = time.perf_counter()
    r = cagir(main.search, tenant_id=uid(q["firma"]), query=q["soru"], k=10, scope="everyone" if q["calisan"] else "support")
    ms = (time.perf_counter() - t0) * 1000
    sira = list(dict.fromkeys(ANAHTAR.get(h["source_id"], "?") for h in r["hits"]))
    dogru = set(q["kaynak"])
    # Eşdeğer kaynaklarda (aynı çözümü anlatan talepler) biri yeter
    esdeger = not gerekli_mi(q)
    ilk = next((i for i, s in enumerate(sira, 1) if s in dogru), None)

    def recall(k):
        n = len(dogru & set(sira[:k]))
        return float(n > 0) if esdeger else n / len(dogru)

    kazanc = sum(1 / math.log2(i + 1) for i, s in enumerate(sira[:5], 1) if s in dogru)
    hedef = sum(1 / math.log2(i + 1) for i in range(1, min(5, max(1, len(dogru & set(sira)) if esdeger else len(dogru))) + 1))
    return {"recall@1": recall(1), "recall@3": recall(3), "recall@5": recall(5), "precision@5": len(dogru & set(sira[:5])) / 5,
            "mrr": 1 / ilk if ilk else 0.0, "ndcg@5": min(1.0, kazanc / hedef), "ms": ms, "sira": sira[:5]}  # fmt: skip


def cevap_olc(q, llm: bool) -> dict:
    gecmis = [{"question": q["gecmis"][0], "answer": q["gecmis"][1]}] if q["gecmis"] else None
    onbellek_bosalt()
    t0 = time.perf_counter()
    r = cagir(main.answer_question, tenant_id=uid(q["firma"]), question=q["soru"], use_llm=llm, history=gecmis,
              scope="everyone" if q["calisan"] else "support")  # fmt: skip
    ms = (time.perf_counter() - t0) * 1000
    cevap = (r.get("answer") or "") if r["answered"] else ""
    kaynak = [ANAHTAR.get(s["source_id"], "?") for s in r.get("sources", [])] if r["answered"] else []
    cevaplanmali = q["sonuc"] in ("answered", "conflict")
    d = {"answered": r["answered"], "cevap": cevap, "kaynak": kaynak, "outcome": r.get("outcome"), "neden": r.get("reason"),
         "ms": ms, "timings": r.get("timings"), "aranan": r.get("question_used")}  # fmt: skip
    if q["sonuc"] is not None:
        d["karar"] = r["answered"] == cevaplanmali
    if cevaplanmali:
        d["dogru"] = r["answered"] and gecti(cevap, q["gerekli"])
        if r["answered"]:
            d["kaynak_dogru"] = bool(set(kaynak) & set(q["kaynak"])) if not gerekli_mi(q) else set(q["kaynak"]) <= set(kaynak)
            d["kaynak_kesinlik"] = len(set(kaynak) & set(q["kaynak"])) / len(kaynak) if kaynak else 0.0
        else:
            d["kaynak_dogru"] = False
        d["kaynak_kapsama"] = len(set(kaynak) & set(q["kaynak"])) / len(q["kaynak"]) if gerekli_mi(q) else float(bool(set(kaynak) & set(q["kaynak"])))
        if q["sonuc"] == "conflict":
            d["celiski"] = r.get("outcome") == "conflict"
    if r["answered"]:
        d["dayanak"] = dayanak(cevap, kaynak)
    d["sizinti"] = [y for y in q["yasak"] if duz(y) in duz(json.dumps(r, ensure_ascii=False))]
    return d


def dayanak(cevap: str, kaynak: list[str]) -> float:
    """Cevap cümlelerinin ne kadarı gösterilen kaynakların metninde karşılık buluyor (sayılar birebir, kelimeler %60)."""
    from grounding import coverage, invented_numbers, numbers

    metin = "\n".join(METIN.get(k, "") for k in kaynak)
    cumle = [c for c in re.split(r"\n+|(?<=[.!?])\s+(?=[A-ZÇĞİÖŞÜ])", cevap) if len(main.tokens(c)) >= 2]
    izin = set(numbers(metin)) | {float(i) for i in range(1, 10)}
    ok = [coverage(re.sub(r"\[\d+\]", "", c), metin) >= 0.6 and not invented_numbers(re.sub(r"\[\d+\]", "", c), izin) for c in cumle]
    return sum(ok) / len(ok) if ok else 1.0


ort = lambda xs: round(statistics.mean(xs), 4) if xs else None


def p95(xs):
    xs = sorted(xs)
    return round(xs[min(len(xs) - 1, math.ceil(0.95 * len(xs)) - 1)], 1) if xs else None


def ozetle(kayit: list[dict]) -> dict:
    al = lambda bolum, k: [float(r[bolum][k]) for r in kayit if r.get(bolum) and r[bolum].get(k) is not None]
    o = {k: ort(al("arama", k)) for k in ("recall@1", "recall@3", "recall@5", "precision@5", "mrr", "ndcg@5")}
    o |= {
        "cevap_dogru": ort(al("cevap", "dogru")),
        "dayanak": ort(al("cevap", "dayanak")),
        "kaynak_dogru": ort(al("cevap", "kaynak_dogru")),
        "baglam_kesinlik": ort(al("cevap", "kaynak_kesinlik")),
        "baglam_kapsama": ort(al("cevap", "kaynak_kapsama")),
        "karar": ort(al("cevap", "karar")),
        "bilmiyorum": ort([float(r["cevap"]["karar"]) for r in kayit if r["q"]["sonuc"] in ("no_source", "insufficient", "blocked")]),
        "gereksiz_red": ort([1 - float(r["cevap"]["answered"]) for r in kayit if r["q"]["sonuc"] in ("answered", "conflict")]),
        "celiski": ort(al("cevap", "celiski")),
        "sizinti": sum(bool(r["cevap"]["sizinti"]) for r in kayit),
        "arama_ort_ms": ort(al("arama", "ms")), "arama_p95_ms": p95(al("arama", "ms")),
        "cevap_ort_ms": ort(al("cevap", "ms")), "cevap_p95_ms": p95(al("cevap", "ms")),
        "soru": len(kayit),
    }  # fmt: skip
    asama = defaultdict(list)
    for r in kayit:
        for k, v in (r["cevap"].get("timings") or {}).items():
            asama[k].append(v)
    o["asama_ort_ms"] = {k: round(statistics.mean(v), 1) for k, v in asama.items()}
    return o


def calistir(llm: bool, tekrar: int, bolum: str | None) -> dict:
    for f in FIRMA:
        print("indeks", f, main.sync_tenant(uid(f), force=True), file=sys.stderr)
    try:  # ilk soru model yükleme süresini ölçmesin
        main.embed(["ısınma"])
        if llm:
            main.chat("Kısa cevap ver.", "Merhaba", num_predict=3)
    except httpx.HTTPError:
        print("Ollama kapalı: güvenli mod ölçülüyor", file=sys.stderr)
    kayit, hata = [], 0
    for _ in range(tekrar):
        for q in sorular.SORULAR:
            if bolum and q["bolum"] != bolum:
                continue
            try:
                kayit.append({"q": q, "arama": arama_olc(q), "cevap": cevap_olc(q, llm)})
            except Exception as e:  # noqa: BLE001  hata oranı da ölçülür
                hata += 1
                print("HATA", q["no"], repr(e), file=sys.stderr)
    r = {"model": main.LLM_MODEL if llm else None, "tekrar": tekrar, "hata_orani": round(hata / max(1, hata + len(kayit)), 4),
         "genel": ozetle(kayit), "bolum": {b: ozetle(x) for b in ("gelistirme", "test") if (x := [r for r in kayit if r["q"]["bolum"] == b])},
         "tur": {t: ozetle([r for r in kayit if r["q"]["tur"] == t]) for t in dict.fromkeys(r["q"]["tur"] for r in kayit)}, "kayit": kayit}  # fmt: skip
    return r


def yazdir(r: dict, ayrinti: bool):
    for ad, o in {"genel": r["genel"], **r["bolum"]}.items():
        print(ad, json.dumps({k: v for k, v in o.items() if k != "asama_ort_ms"}, ensure_ascii=False))
    print("aşamalar", r["genel"]["asama_ort_ms"], "hata", r["hata_orani"])
    for t, o in r["tur"].items():
        print(f"  {t:<11} arama r@5={o['recall@5']} mrr={o['mrr']} | doğru={o['cevap_dogru']} karar={o['karar']} kaynak={o['kaynak_dogru']} sızıntı={o['sizinti']}")
    if ayrinti:
        for x in r["kayit"]:
            q, c, a = x["q"], x["cevap"], x["arama"]
            if c.get("dogru") is False or c.get("karar") is False or c["sizinti"] or (a and a["recall@5"] < 1):
                print(f"- {q['no']} [{q['tur']}/{q['bolum'][:4]}] {q['soru']} | bekl {q['kaynak']} {q['sonuc']} | arama {a and a['sira']} | {c['outcome'] or c['neden']} {c['kaynak']} | {c['cevap'][:170]!r} {c['aranan'] or ''} {c['sizinti'] or ''}")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    for a in ("--yukle", "--sil", "--modelsiz", "--ayrinti", "--coklu"):
        ap.add_argument(a, action="store_true")
    ap.add_argument("--tekrar", type=int, default=1)
    ap.add_argument("--bolum", choices=["gelistirme", "test"])
    ap.add_argument("--cikti")
    args = ap.parse_args()
    logging.disable(logging.WARNING)
    if args.coklu:
        sorular.SORULAR = sorular.COKLU_EK
    if args.sil:
        sil()
    elif args.yukle:
        yukle()
        print("Sentetik firmalar yüklendi.")
    else:
        sonuc = calistir(not args.modelsiz, args.tekrar, args.bolum)
        yazdir(sonuc, args.ayrinti)
        if args.cikti:
            with open(args.cikti, "w", encoding="utf-8", newline="\n") as f:
                json.dump(sonuc, f, ensure_ascii=False, indent=1, default=str)
