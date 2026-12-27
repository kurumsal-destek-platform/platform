"""Asistan yük ölçümü: aynı anda 20 soru.  docker compose exec rag python eval/ask_load.py [--kisi 20]

Beklenen: hepsi cevap alır, Ollama'ya aynı anda en fazla MODEL_SLOTS çağrı gider, sıra uzarsa makale parçası gösterilir."""

import argparse
import os
import statistics
import sys
import time
from concurrent.futures import ThreadPoolExecutor

import httpx

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, ".."), HERE]
import run_eval

QUESTIONS = [
    "VPN bağlanmıyor ne yapmalıyım", "Yazıcı çıktı vermiyor", "Şifremi unuttum", "Outlook sürekli şifre soruyor", "Bilgisayarım çok yavaş",
    "Teams'te sesim gitmiyor", "Wi-Fi'ye bağlanamıyorum", "Posta kutum doldu", "Yeni program nasıl kurarım", "Hesabım kilitlendi",
]  # fmt: skip

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--kisi", type=int, default=20)
    ap.add_argument("--tenant", default="Anka Lojistik")
    a = ap.parse_args()
    url, head = os.getenv("SMOKE_RAG", "http://localhost:8000"), {"x-internal-key": os.getenv("INTERNAL_API_KEY", "")}
    tid = run_eval.tenant_id(a.tenant)

    def one(i: int) -> tuple[float, dict]:
        t0 = time.time()
        r = httpx.post(f"{url}/ask", headers=head, timeout=120, json={"tenant_id": tid, "question": QUESTIONS[i % len(QUESTIONS)]})
        return time.time() - t0, r.json() if r.status_code == 200 else {"error": r.status_code}

    t0 = time.time()
    with ThreadPoolExecutor(a.kisi) as ex:
        res = list(ex.map(one, range(a.kisi)))
    times = sorted(t for t, _ in res)
    ok = [r for _, r in res if r.get("answered")]
    q = httpx.get(f"{url}/health", timeout=10).json()["queue"]
    print(f"{a.kisi} eşzamanlı soru, toplam {time.time() - t0:.1f} sn")
    print(f"cevaplanan {len(ok)}/{a.kisi} · modelin yazdığı {sum(r['generated'] for r in ok)} · hata {sum('error' in r for _, r in res)}")
    print(f"süre: medyan {statistics.median(times):.1f} sn, en yavaş {times[-1]:.1f} sn · aynı anda en çok {q['peak']} model çağrısı (sınır {q['slots']})")
