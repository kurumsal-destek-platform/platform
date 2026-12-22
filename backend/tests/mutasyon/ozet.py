"""Stryker.NET JSON raporlarından Türkçe özet (dosya bazında mutasyon puanı).

python3 backend/tests/mutasyon/ozet.py <rapor1.json> [<rapor2.json> ...] > OZET.md
"""

import json
import os
import sys

TESPIT = {"Killed", "Timeout"}
KACAN = {"Survived", "NoCoverage"}


def main(paths: list[str], tum: bool = False) -> None:
    satirlar = []
    toplam_t = toplam_k = toplam_nc = 0
    kacanlar = []
    for p in paths:
        with open(p, encoding="utf-8") as f:
            d = json.load(f)
        for yol, dosya in sorted(d.get("files", {}).items()):
            ms = dosya.get("mutants", [])
            t = sum(1 for m in ms if m.get("status") in TESPIT)
            k = sum(1 for m in ms if m.get("status") in KACAN)
            toplam_nc += sum(1 for m in ms if m.get("status") == "NoCoverage")
            if t + k == 0:
                continue
            toplam_t += t
            toplam_k += k
            satirlar.append((os.path.basename(yol), t, k, 100 * t / (t + k)))
            for m in ms:
                if m.get("status") == "Survived" and (tum or len(kacanlar) < 15):
                    loc = m.get("location", {}).get("start", {})
                    kacanlar.append(
                        f"{os.path.basename(yol)}:{loc.get('line')} — {m.get('mutatorName')}: `{(m.get('replacement') or '')[:60]}`"
                    )
    puan = 100 * toplam_t / max(1, toplam_t + toplam_k)
    print("# Mutasyon testi sonucu\n")
    print(
        f"**Mutasyon puanı: %{puan:.1f}** — {toplam_t + toplam_k} yapay hatanın {toplam_t} tanesi testlerce yakalandı.\n"
    )
    kapsanan = 100 * toplam_t / max(1, toplam_t + toplam_k - toplam_nc)
    print(
        f"Testlerin çalıştırdığı kodda: **%{kapsanan:.1f}** ({toplam_nc} mutasyon hiçbir testin çalıştırmadığı kodda; "
        "çoğu veritabanı gerektiren yollar, bunlar smoke testiyle sınanır).\n"
    )
    print("| Dosya | Yakalanan | Kaçan | Puan |")
    print("|---|---:|---:|---:|")
    for ad, t, k, s in sorted(satirlar, key=lambda x: -x[3]):
        print(f"| {ad} | {t} | {k} | %{s:.0f} |")
    if kacanlar:
        print(
            "\nKaçan mutasyonlardan örnekler (testlerin henüz fark etmediği değişiklikler):\n"
        )
        for k in kacanlar:
            print(f"- {k}")


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if a != "--tum"]
    main(args, tum="--tum" in sys.argv)
