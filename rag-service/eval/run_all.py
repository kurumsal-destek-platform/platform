"""Bütün yapay zekâ ölçümleri tek komutla.  Çalıştırma (proje klasöründe):
    docker compose exec rag python eval/run_all.py               # hepsi (GPU'da ~2-3 dk)
    docker compose exec rag python eval/run_all.py --hizli       # asistan cevabını modele yazdırmadan
    docker compose exec rag python eval/run_all.py --nl-model    # ek: filtreyi tamamen modele yazdırma karşılaştırması

Ölçülenler: asistan cevap doğruluğu, "bilmiyorum" isabeti, tekrar eden talep uyarısı, kümeleme kalitesi,
doğal dil filtresi, önerilerde kaynak ve özetlerde uydurma sayı denetimi. Sonuç: eval/DEGERLENDIRME.md ve eval/DEGERLENDIRME.json
"""

import argparse
import json
import os
import re
import statistics
import sys
import time
from datetime import date, timedelta

import httpx
import psycopg

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, ".."), HERE]
import calibrate
import nl_eval
import run_eval

import main
import nlquery as nl
import recurring


def pct(a: int, b: int) -> str:
    return f"%{100 * a / b:.0f} ({a}/{b})" if b else "ölçülmedi"


def jsonl(name: str) -> list[dict]:
    with open(os.path.join(HERE, name), encoding="utf-8") as f:
        return [json.loads(x) for x in f if x.strip()]


def assistant(tenant: str, use_llm: bool) -> dict:
    with open(os.path.join(HERE, "questions.json"), encoding="utf-8") as f:
        rows = run_eval.run(tenant, json.load(f), use_llm)["rows"]
    ins, oos = [r for r in rows if r["expect"]], [r for r in rows if not r["expect"]]
    return {
        "dogru": sum(r["ok"] for r in ins), "soru": len(ins), "red": sum(r["ok"] for r in oos), "kapsam_disi": len(oos),
        "medyan_ms": statistics.median(r["ms"] for r in rows), "llm": use_llm,
        "hatalar": [f"{r['verdict']}: {r['q']}" for r in rows if not r["ok"]],
    }  # fmt: skip


def vectors(items: list[recurring.Item]):
    try:
        return "anlam (bge-m3)", main.embed([i.text for i in items]), main.RECUR_THRESHOLD
    except httpx.HTTPError:
        return "kelime (Ollama kapalı)", recurring.keyword_vectors([i.text for i in items]), main.RECUR_KW_THRESHOLD


def clustering() -> dict:
    items, truth = calibrate.load()
    mode, vecs, threshold = vectors(items)
    s = calibrate.pair_scores(recurring.agglomerate(vecs, threshold, recurring.pair_similarity(vecs, items)), truth)
    return {
        "yontem": mode, "esik": threshold, "talep": len(items), "gercek_kume": len({t for t in truth if t}), "bulunan": s["clusters"],
        "kesinlik": round(s["precision"], 3), "duyarlilik": round(s["recall"], 3), "f1": round(s["f1"], 3),
        "gurultu_dogru": s["noise_ok"], "gurultu": s["noise"], "silhouette": round(recurring.silhouette(vecs, s["labels"]), 3),
    }  # fmt: skip


def duplicates() -> dict:
    items, truth = calibrate.load()
    drafts = jsonl("duplicates.jsonl")
    mode, vecs, _ = vectors(items + [recurring.Item("", d["title"], d["description"]) for d in drafts])
    pool, sims = vecs[: len(items)], None
    hit = quiet = wrong = missed = 0
    bad = []
    for d, v in zip(drafts, vecs[len(items) :], strict=True):
        sims = pool @ v
        best = int(sims.argmax())
        warned = sims[best] >= main.DUP_THRESHOLD
        if d["expect"] is None:
            quiet += not warned
            wrong += warned
        else:
            ok = warned and truth[best] == d["expect"]
            hit += ok
            missed += not ok
        if (d["expect"] is None) == bool(warned):
            bad.append(f"{d['title']} (en yakın: {items[best].title}, {sims[best]:.2f})")
    pos = sum(d["expect"] is not None for d in drafts)
    return {"yontem": mode, "esik": main.DUP_THRESHOLD, "yakalanan": hit, "tekrar": pos, "sessiz": quiet, "yeni": len(drafts) - pos, "hatalar": bad}


def nl_filters(full_model: bool, tenant: str = "00000000-0000-0000-0000-000000000000") -> dict:
    ctx, items = nl_eval.load()
    now = nl_eval.datetime.fromisoformat(ctx["now"])
    people = [nl.Person(**p) for p in ctx["people"]]
    out = {"kurallar": nl_eval.score(items, [nl_eval.rules_only(ctx, i["q"]) for i in items])}
    main._query_cache.clear()
    answers, times, by_model = [], [], 0
    for i in items:
        t0 = time.time()
        r = main.parse_query(tenant, i["q"], ctx["categories"], ctx["departments"], people, now)
        times.append(time.time() - t0)
        by_model += r["mode"] == "model"
        answers.append(nl_eval.normalize(r["filter"], r["group_by"], r["metric"]) if r["understood"] else None)
    out["servis"] = nl_eval.score(items, answers)
    out["servis"]["sure"] = {"medyan_sn": round(statistics.median(times), 3), "en_yavas_sn": round(max(times), 2), "modele_giden": by_model}
    if full_model:
        got = [ask_full_model(ctx, i["q"]) for i in items]
        for i, g in zip(items, got, strict=True):
            want = (i["expect"] or {}).get("created_to")
            if g and want and g["created_to"] == (date.fromisoformat(want) - timedelta(days=1)).isoformat():
                g["created_to"] = want
        out["model"] = nl_eval.score(items, got)
    return out


def ask_full_model(ctx: dict, q: str) -> dict | None:
    """Karşılaştırma: tarih dahil bütün filtreyi model yazar (üretimde kullanılmaz)."""
    system = (
        "Kullanıcının Türkçe cümlesini destek talebi filtresine çevir, JSON döndür. Cümlede geçmeyen alanı boş bırak ([] / \"\" / false / none). "
        f"Bugün {ctx['now'][:10]}. Tarihler YYYY-MM-DD, created_to hariç. Kişiler: "
        + ", ".join(f"{p['name']}={p['id']}" for p in ctx["people"])
    )
    try:
        d = json.loads(main.chat(system, q, num_predict=300, timeout=60, schema=nl.full_schema(ctx["categories"], ctx["departments"])))
    except (httpx.HTTPError, ValueError):
        return None
    f = d["filters"]
    # Biçim farkı hata sayılmasın: "none", "Ad=kimlik" ya da ad yazımı ve bitiş gününün dahil/hariç olması hoş görülür
    for k in ("assignee", "reporter"):
        v = str(f.get(k) or "")
        f[k] = next((p["id"] for p in ctx["people"] if p["id"] in v or p["name"] == v), None if v.lower() in ("", "none", "null") else v)
    out = {**nl_eval.EMPTY, **{k: v for k, v in f.items() if v not in ("", None)}, "metric": d["metric"]}
    out["group_by"] = None if d["group_by"] == "none" else d["group_by"]
    return {k: sorted(out[k]) if isinstance(out.get(k), list) else out.get(k) for k in nl_eval.FIELDS}


def suggestions(tenant: str) -> dict:
    r = main.find_recurring(tenant, days=365, budget=None, fresh=True)
    rows = []
    for c in r["clusters"][:12]:
        s = main.suggest_problem(tenant, c["ticket_ids"], c["title"])
        rows.append({"baslik": c["title"], "talep": c["count"], "kisi": c["people"], "yontem": s["mode"], "oneri": s["suggestion"]})
    given = [x for x in rows if x["oneri"]]
    return {"kume": len(rows), "mod": r["mode"], "oneri": len(given), "kaynakli": sum(bool(x["oneri"]["sources"]) for x in given), "ornekler": rows}


RESULTS = [
    (["Tarih: Kasım 2026", "Departman: Muhasebe", "SLA aşıldı"], 12, "count", None, [("Donanım", 8, None), ("E-posta", 4, None)], "category"),
    (["Durum: Açık"], 37, "count", None, [("Ağ/VPN", 15, None), ("Yazılım/Lisans", 13, None), ("Diğer", 9, None)], "category"),
    (["Tarih: Son 30 gün"], 84, "avg_resolution_hours", 6.4, [("Ağ/VPN", 31, 3.2), ("Donanım", 28, 11.7), ("E-posta", 25, 4.5)], "category"),
    (["Tarih: Bu yıl"], 1240, "csat", 4.31, [("Satış", 410, 4.6), ("Depo", 395, 3.9)], "department"),
    (["Atanan: Ali Demir", "Durum: Çözülen"], 23, "count", None, [], None),
    (["Kategori: Ağ/VPN", "Tarih: Geçen hafta"], 9, "count", None, [("Satış", 5, None), ("Lojistik", 4, None)], "department"),
    (["Öncelik: Kritik/Yüksek", "Atanmamış"], 3, "count", None, [], None),
    (["Departman: Depo"], 56, "count", None, [("2026-10", 14, None), ("2026-11", 22, None), ("2026-12", 20, None)], "month"),
]  # fmt: skip


def summaries() -> dict:
    """Bağımsız denetim: servis içi kontrole güvenmeden, özetteki her rakam girdide aranır."""
    main._query_cache.clear()
    rows, bad = [], []
    for chips, total, metric, value, groups, group_by in RESULTS:
        req = main.SummaryRequest(
            tenant_id="eval", chips=chips, total=total, metric=metric, value=value, group_by=group_by,
            groups=[{"key": k, "count": n, "value": v} for k, n, v in groups],
        )  # fmt: skip
        r = main.summarize_result(req)
        given = json.dumps([chips, total, value, groups], ensure_ascii=False).replace(".", ",")
        allowed = set(re.findall(r"\d+(?:,\d+)?", given)) | set(re.findall(r"\d+", given))
        extra = [n for n in re.findall(r"\d+(?:,\d+)?", r["summary"].replace(".", ",")) if n.strip(",") not in allowed]
        rows.append({"ozet": r["summary"], "yontem": r["mode"]})
        bad += extra
    return {"ozet": len(rows), "modelden": sum(x["yontem"] == "model" for x in rows), "uydurma_sayi": len(bad), "ornekler": rows}


def explain(diff: dict) -> str:
    if len(diff) == len(nl_eval.FIELDS):
        return "anlaşılamadı"
    return "; ".join(f"{k}: beklenen {v['beklenen']}, gelen {v['gelen']}" if isinstance(v, dict) else "filtre üretmemeliydi" for k, v in diff.items())


def write(res: dict, path: str) -> str:
    a, d, c, n, s, z = (res.get(k) for k in ("asistan", "tekrar", "kumeleme", "nl", "oneri", "ozet"))
    count = lambda r, split: (sum(x["ok"] for x in r["rows"] if x["split"] in split), sum(x["split"] in split for x in r["rows"]))
    main60 = ("dev", "test")
    lines = [
        "# Yapay zekâ değerlendirme raporu", "",
        f"- Tarih: {time.strftime('%Y-%m-%d %H:%M')} · Modeller: {main.EMBED_MODEL} / {main.LLM_MODEL}"
        + (" · dil modeli **işlemcide** (GPU kapalı)" if main.LLM_OPTIONS.get("num_gpu") == 0 else ""),
        "- Üretim: `docker compose exec rag python eval/run_all.py`", "",
        "| Ölçüt | Sonuç | Hedef |", "|---|---|---|",
    ]  # fmt: skip
    if a:
        lines += [
            f"| Asistan: doğru makaleden cevap | **{pct(a['dogru'], a['soru'])}** | |",
            f"| Asistan: \"bilmiyorum\" isabeti (kapsam dışı, güvenlik, başka firma) | **{pct(a['red'], a['kapsam_disi'])}** | |",
        ]
    lines += [
        f"| Tekrar eden talep uyarısı: tekrarı yakaladı | **{pct(d['yakalanan'], d['tekrar'])}** | |",
        f"| Tekrar eden talep uyarısı: yeni sorunda sustu | **{pct(d['sessiz'], d['yeni'])}** | |",
        f"| Kümeleme: kesinlik / duyarlılık / F1 | **{c['kesinlik']:.2f} / {c['duyarlilik']:.2f} / {c['f1']:.2f}** | |",
        f"| Kümeleme: ilgisiz talebi dışarıda bıraktı | **{pct(c['gurultu_dogru'], c['gurultu'])}** | |",
        f"| Kümeleme: silhouette | **{c['silhouette']:.2f}** | |",
        f"| Doğal dil filtresi: tüm alanlar doğru (60 soru) | **{pct(*count(n['servis'], main60))}** | ≥ %85 |",
        f"| Doğal dil filtresi: en yavaş cevap | **{n['servis']['sure']['en_yavas_sn']} sn** | < 4 sn |",
    ]
    if s:
        lines.append(f"| Küme önerisi: en az bir kaynağı olan | **{pct(s['kaynakli'], s['oneri'])}** | %100 |")
    lines += [f"| Özetlerde uydurma sayı | **{z['uydurma_sayi']}** ({z['ozet']} özet) | 0 |", ""]
    if not a:
        lines += ["> Asistan ve küme önerisi ölçülmedi: demo veritabanına ulaşılamadı.", ""]

    lines += ["## Doğal dil filtresi", "", "Bir soru ancak bütün alanları doğruysa doğru sayılır.", "",
              "| Yöntem | Geliştirme (40) | Test (20) | 60 soru | Zor cümleler (12) |", "|---|---|---|---|---|"]  # fmt: skip
    names = {"kurallar": "Sadece kurallar", "servis": "**Servis (kural + gerekirse kategori tahmini)**", "model": "Tüm filtreyi model yazarsa"}
    for k, label in names.items():
        if k in n:
            lines.append(f"| {label} | " + " | ".join(pct(*count(n[k], x)) for x in (("dev",), ("test",), main60, ("zor",))) + " |")
    lines += ["", f"Medyan süre {n['servis']['sure']['medyan_sn']} sn; {n['servis']['sure']['modele_giden']} soruda kategori tahmin edildi (firmanın geçmiş talepleri + dil modeli).", "",
              "Alan bazında (servis, ilgili sorularda):", "", "| Alan | Doğru |", "|---|---|"]  # fmt: skip
    lines += [f"| `{k}` | {pct(*v)} |" for k, v in n["servis"]["fields"].items()]
    wrong = [x for x in n["servis"]["rows"] if not x["ok"]]
    lines += ["", "Hatalılar:", ""] + ([f"- ({x['split']}) {x['q']} → {explain(x['diff'])}" for x in wrong] or ["- yok"])
    lines += ["", "## Kümeleme ve tekrar uyarısı", "",
              f"{c['talep']} etiketli talep, {c['gercek_kume']} gerçek sorun; bulunan küme {c['bulunan']}. Yöntem {c['yontem']}, eşik {c['esik']}.",
              f"Tekrar uyarısı eşiği {d['esik']}. Hatalılar: " + ("; ".join(d["hatalar"]) or "yok")]  # fmt: skip
    if a:
        lines += ["", "## Asistan", "", f"Dil modeli {'açık' if a['llm'] else 'kapalı'}, medyan {a['medyan_ms'] / 1000:.1f} sn. Hatalılar: " + ("; ".join(a["hatalar"]) or "yok")]
    if s:
        lines += ["", "## Demo verisinde bulunan kümeler", "", "| Küme | Talep / kişi | Geçici çözüm önerisi | Kaynak |", "|---|---|---|---|"]
        for x in s["ornekler"]:
            o = x["oneri"]
            lines.append(f"| {x['baslik']} | {x['talep']} / {x['kisi']} | " + (f"{o['workaround'][:140]} | {len(o['sources'])} |" if o else "öneri yok | – |").replace("\n", " "))
    lines += ["", "## Özet örnekleri", ""] + [f"- ({x['yontem']}) {x['ozet']}" for x in z["ornekler"]]
    lines += ["", "## Ölçümün sınırları", "",
              "- Sorular, etiketli talepler ve tekrar taslakları yapay zekâ yardımıyla yazılmış sentetik örneklerdir; gerçek kullanıcı cümlesi değildir. Etiketleri ekip gözden geçirmelidir.",
              "- Kümeleme eşiği bu 50 talep üzerinde seçildi; başka firmada yeniden bakılmalıdır (`python eval/calibrate.py`).",
              "- \"Zor\" cümleler kategori tahmininin eşikleri seçilirken kullanıldı; bağımsız test sayılmaz.",
              "- Test bölümünün **ilk** koşusunda sonuç 19/20 idi. Hatalı soru görülüp durum kuralı düzeltildiği için sonraki 20/20 bağımsız ölçüm değildir.",
              "- \"Tüm filtreyi model yazarsa\" satırı tek ve kısa bir yönergeyle ölçüldü; yönerge geliştirilirse yükselebilir.",
              "- Test bölümündeki 20 soruya bakılarak kural değiştirilmemelidir; değiştirilirse yeni test sorusu yazılmalıdır."]  # fmt: skip
    text = "\n".join(lines) + "\n"
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    with open(path[:-3] + ".json", "w", encoding="utf-8", newline="\n") as f:
        json.dump(res, f, ensure_ascii=False, indent=1, default=str)
    return text


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--tenant", default="Anka Lojistik")
    ap.add_argument("--hizli", action="store_true", help="asistan cevabını modele yazdırma")
    ap.add_argument("--nl-model", action="store_true", help="filtreyi tamamen modele yazdırıp karşılaştır")
    ap.add_argument("--sadece-nl", action="store_true", help="sadece doğal dil filtresini ölç ve yazdır")
    ap.add_argument("--cikti", default=os.path.join(HERE, "DEGERLENDIRME.md"))
    args = ap.parse_args()
    if args.sadece_nl:
        r = nl_filters(args.nl_model, run_eval.tenant_id(args.tenant))
        print(json.dumps({k: {s: sum(x["ok"] for x in v["rows"] if x["split"] == s) for s in ("dev", "test", "zor")} | v.get("sure", {}) for k, v in r.items()}, ensure_ascii=False))
        sys.exit()
    result = {"tekrar": duplicates(), "kumeleme": clustering(), "ozet": summaries()}
    try:
        tid = run_eval.tenant_id(args.tenant)
        main.sync_tickets(tid)
        result["nl"] = nl_filters(args.nl_model, tid)
        result["asistan"] = assistant(tid, not args.hizli)
        result["oneri"] = suggestions(tid)
    except psycopg.OperationalError as e:
        print("Veritabanı yok, asistan ölçümü atlandı:", str(e).splitlines()[0])
        result["nl"] = nl_filters(args.nl_model)
    print(write(result, args.cikti))
