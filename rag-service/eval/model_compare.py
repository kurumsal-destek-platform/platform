"""Model seçimi: doğruluk / hız / bellek tablosu.  docker compose exec rag python eval/model_compare.py qwen2.5:3b qwen2.5:7b

İndirilmemiş modeli atlar (indirmek için bilgisayarda: ollama pull <model>)."""

import os
import sys
import time

import httpx

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, ".."), HERE]
import nl_eval
import run_all
import run_eval

import main

if __name__ == "__main__":
    models = sys.argv[1:] or ["qwen2.5:3b", "qwen2.5:7b"]
    have = {m["name"] for m in httpx.get(f"{main.OLLAMA_URL}/api/tags", timeout=10).json()["models"]}
    tid = run_eval.tenant_id("Anka Lojistik")
    ctx, items = nl_eval.load()
    items = [i for i in items if i["split"] == "test"]
    print("| Model | Bellek | Hız | Asistan doğru | \"Bilmiyorum\" isabeti | Cevap medyanı | Filtreyi tek başına yazma (20 soru) | Modelden geçen özet |")
    print("|---|---|---|---|---|---|---|---|")
    for m in models:
        if m not in have:
            print(f"| {m} | indirilmemiş | | | | | | |")
            continue
        main.LLM_MODEL = m
        main.chat("Kısa cevap ver.", "Merhaba", num_predict=5, timeout=300)
        r = httpx.post(f"{main.OLLAMA_URL}/api/generate", timeout=300, json={
            "model": m, "prompt": "VPN bağlantısı koptuğunda yapılacakları anlat.", "stream": False,
            "options": {"num_predict": 120, **main.LLM_OPTIONS}}).json()  # fmt: skip
        mem = next(x for x in httpx.get(f"{main.OLLAMA_URL}/api/ps", timeout=10).json()["models"] if x["name"] == m)
        out = sys.stdout
        sys.stdout = open(os.devnull, "w")  # noqa: SIM115
        t0 = time.time()
        a = run_all.assistant(tid, True)
        f = nl_eval.score(items, [run_all.ask_full_model(ctx, i["q"]) for i in items])["rows"]
        z = run_all.summaries()
        sys.stdout = out
        print(f"| {m} | {mem['size'] / 1e9:.1f} GB (GPU'da {mem['size_vram'] / 1e9:.1f}) | {r['eval_count'] / (r['eval_duration'] / 1e9):.0f} token/sn "
              f"| {run_all.pct(a['dogru'], a['soru'])} | {run_all.pct(a['red'], a['kapsam_disi'])} | {a['medyan_ms'] / 1000:.1f} sn "
              f"| {run_all.pct(sum(x['ok'] for x in f), len(f))} | {run_all.pct(z['modelden'], z['ozet'])} |")  # fmt: skip
        print(f"{m}: {time.time() - t0:.0f} sn sürdü", file=sys.stderr)
