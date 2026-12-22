"""ZAP JSON raporlarından Türkçe özet çıkarır (OZET.md) ve yüksek riskli bulgu varsa 1 ile çıkar.

python3 security/zap/ozet.py security/zap/sonuc
"""

import json
import os
import sys

RISK = {"3": "Yüksek", "2": "Orta", "1": "Düşük", "0": "Bilgi"}


def oku(yol: str) -> list[dict]:
    if not os.path.exists(yol):
        return []
    with open(yol, encoding="utf-8") as f:
        d = json.load(f)
    # Aynı bulgu birden çok "site" altında (127.0.0.1 ve 127.0.0.1:5173) tekrar gelebilir: ada ve kurala göre birleştir
    out: dict[tuple, dict] = {}
    for site in d.get("site", []):
        for a in site.get("alerts", []):
            ad = a.get("alert") or a.get("name")
            k = (ad, a.get("pluginid"))
            b = out.setdefault(
                k,
                {
                    "ad": ad,
                    "risk": str(a.get("riskcode", "0")),
                    "sayi": 0,
                    "kural": a.get("pluginid"),
                    "ornek": (a.get("instances") or [{}])[0].get("uri", ""),
                },
            )
            b["sayi"] = max(
                b["sayi"], int(a.get("count") or len(a.get("instances", [])))
            )
    return list(out.values())


def main(klasor: str) -> int:
    satirlar = ["# OWASP ZAP güvenlik taraması — özet\n"]
    yuksek = 0
    for ad, dosya in (
        ("Arayüz (pasif tarama)", "arayuz.json"),
        ("API (oturum açmış aktif tarama)", "api.json"),
    ):
        bulgular = sorted(
            oku(os.path.join(klasor, dosya)), key=lambda x: (-int(x["risk"]), x["ad"])
        )
        sayac = {k: sum(1 for b in bulgular if b["risk"] == k) for k in RISK}
        yuksek += sayac["3"]
        satirlar.append(f"## {ad}\n")
        satirlar.append(" · ".join(f"{RISK[k]}: **{sayac[k]}**" for k in RISK) + "\n")
        if bulgular:
            satirlar.append("| Risk | Bulgu | Kural | Yer sayısı | Örnek |")
            satirlar.append("|---|---|---:|---:|---|")
            for b in bulgular:
                satirlar.append(
                    f"| {RISK[b['risk']]} | {b['ad']} | {b['kural']} | {b['sayi']} | `{b['ornek'][:70]}` |"
                )
        else:
            satirlar.append("Bulgu yok.")
        satirlar.append("")
    satirlar.append(
        f"Sonuç: {'✗ ' + str(yuksek) + ' yüksek riskli bulgu' if yuksek else '✓ yüksek riskli bulgu yok'}\n"
    )
    metin = "\n".join(satirlar)
    with open(os.path.join(klasor, "OZET.md"), "w", encoding="utf-8") as f:
        f.write(metin)
    print(metin)
    return 1 if yuksek else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1] if len(sys.argv) > 1 else "security/zap/sonuc"))
