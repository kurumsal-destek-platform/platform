"""k6 sonuçlarından (loadtest/sonuc/*.json) Türkçe rapor + grafik üretir.

    python3 loadtest/rapor.py loadtest/sonuc

Çıktı: RAPOR.md, olcekleme.png, indeks-karsilastirma.png (matplotlib yoksa grafiksiz).
"""

import glob
import json
import os
import platform
import re
import sys
from datetime import datetime, timezone

TURLER = [
    ("taleplerim", "Çalışan: kendi talepleri"),
    ("bilgi_bankasi", "Çalışan: bilgi bankası araması"),
    ("yeni_talep", "Çalışan: yeni talep açma"),
    ("kuyruk", "Destek: açık talep kuyruğu"),
    ("talep_detayi", "Destek: talep detayı"),
    ("pano", "Yönetici: gösterge paneli"),
    ("sla_raporu", "Yönetici: SLA raporu"),
    ("mesaj", "Destek: talebe mesaj"),
    ("giris", "Giriş"),
    ("asistan", "Asistan sorusu (yapay zekâ, genel p95'e girmez)"),
]


def yukle(klasor: str) -> dict[str, dict]:
    out = {}
    for p in sorted(glob.glob(os.path.join(klasor, "*.json"))):
        ad = os.path.splitext(os.path.basename(p))[0]
        with open(p, encoding="utf-8") as f:
            out[ad] = json.load(f)
    return out


def m(d: dict, ad: str, alan: str, varsayilan=None):
    v = d["metrics"].get(ad, {}).get("values", {})
    return v.get(alan, varsayilan)


def ozet(d: dict) -> dict:
    # Asistan hariç süreler; bu ayrımı yapmayan eski sonuç dosyalarında bütün istekler
    sure = "islem{grup:uygulama}" if "islem{grup:uygulama}" in d["metrics"] else "http_req_duration"
    return {
        "istek_sn": m(d, "http_reqs", "rate", 0.0),
        "istek": m(d, "http_reqs", "count", 0),
        "p50": m(d, sure, "med", 0.0),
        "p95": m(d, sure, "p(95)", 0.0),
        "p99": m(d, sure, "p(99)", 0.0),
        "hata": m(d, "http_req_failed", "rate", 0.0) * 100,
        "esikler": all(t["ok"] for t in _esikler(d)),
    }


def _esikler(d: dict) -> list[dict]:
    out = []
    for ad, met in d["metrics"].items():
        for esik, sonuc in (met.get("thresholds") or {}).items():
            out.append({"metrik": ad, "esik": esik, "ok": sonuc.get("ok", True)})
    return out


def tur_p95(d: dict, tur: str):
    return m(d, f"islem{{tur:{tur}}}", "p(95)")


def vus(ad: str) -> int:
    x = re.search(r"(\d+)$", ad)
    return int(x.group(1)) if x else 0


def grafik(klasor: str, indeksli: list[tuple[int, dict]], karsilastirma) -> list[str]:
    try:
        import matplotlib

        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except ImportError:
        return []
    cikti = []
    if indeksli:
        x = [v for v, _ in indeksli]
        fig, ax1 = plt.subplots(figsize=(7, 4), dpi=130)
        ax1.plot(
            x,
            [o["p95"] for _, o in indeksli],
            marker="o",
            color="#2a6fdb",
            label="p95 yanıt süresi (ms)",
        )
        ax1.plot(
            x,
            [o["p50"] for _, o in indeksli],
            marker="o",
            color="#8fb3ee",
            label="medyan (ms)",
        )
        ax1.set_xlabel("Eşzamanlı kullanıcı")
        ax1.set_ylabel("Yanıt süresi (ms)")
        ax1.set_xticks(x)
        ax1.grid(alpha=0.25)
        ax2 = ax1.twinx()
        ax2.bar(
            x,
            [o["istek_sn"] for _, o in indeksli],
            width=[v * 0.25 for v in x],
            alpha=0.18,
            color="#1b9e77",
            label="istek/sn",
        )
        ax2.set_ylabel("İstek / saniye")
        h1, l1 = ax1.get_legend_handles_labels()
        h2, l2 = ax2.get_legend_handles_labels()
        ax1.legend(h1 + h2, l1 + l2, loc="upper left", fontsize=8, frameon=False)
        ax1.set_title("Yük arttıkça yanıt süresi ve kapasite")
        fig.tight_layout()
        fig.savefig(os.path.join(klasor, "olcekleme.png"))
        plt.close(fig)
        cikti.append("olcekleme.png")
    if karsilastirma:
        (_, a), (_, b) = karsilastirma
        etiketler = [
            t
            for t, _ in TURLER
            if tur_p95(a, t) is not None and tur_p95(b, t) is not None
        ]
        if etiketler:
            import numpy as np

            y = np.arange(len(etiketler))
            fig, ax = plt.subplots(figsize=(7, 0.55 * len(etiketler) + 1.2), dpi=130)
            ax.barh(
                y - 0.2,
                [tur_p95(b, t) for t in etiketler],
                height=0.38,
                color="#c9c9c9",
                label="indekssiz",
            )
            ax.barh(
                y + 0.2,
                [tur_p95(a, t) for t in etiketler],
                height=0.38,
                color="#2a6fdb",
                label="indeksli",
            )
            ad = dict(TURLER)
            ax.set_yticks(y, [ad[t] for t in etiketler], fontsize=8)
            ax.invert_yaxis()
            ax.set_xlabel("p95 yanıt süresi (ms) — 100 eşzamanlı kullanıcı")
            ax.grid(axis="x", alpha=0.25)
            ax.legend(frameon=False, fontsize=8)
            ax.set_title("Performans indekslerinin etkisi")
            fig.tight_layout()
            fig.savefig(os.path.join(klasor, "indeks-karsilastirma.png"))
            plt.close(fig)
            cikti.append("indeks-karsilastirma.png")
    return cikti


def main(klasor: str) -> None:
    veri = yukle(klasor)
    if not veri:
        sys.exit(f"{klasor} içinde k6 sonucu yok")
    indeksli = sorted(
        ((vus(ad), ozet(d)) for ad, d in veri.items() if ad.startswith("indeksli-")),
        key=lambda x: x[0],
    )
    karsilastirma = None
    if "indeksli-100" in veri and "indekssiz-100" in veri:
        karsilastirma = (
            ("indeksli-100", veri["indeksli-100"]),
            ("indekssiz-100", veri["indekssiz-100"]),
        )
    resimler = grafik(klasor, indeksli, karsilastirma)

    talep = ""
    tp = os.path.join(klasor, "talep-sayisi.txt")
    if os.path.exists(tp):
        with open(tp, encoding="utf-8") as f:
            talep = f.read().strip()

    s = []
    s.append("# ESENN yük testi sonuçları\n")
    s.append(
        f"Tarih: {datetime.now(timezone.utc):%Y-%m-%d %H:%M} UTC · Ortam: {os.getenv('ORTAM', platform.node())} · "
        f"Veritabanında {talep or '?'} talep · Araç: k6\n"
    )
    s.append(
        "Senaryo: gerçek bir mesai saati karışımı (çalışan %35 kendi talepleri, %20 bilgi bankası araması, "
        "%3 yeni talep; destek ekibi %20 kuyruk, %13 talep detayı; yönetici %8 pano, %4 SLA raporu). "
        "Her sanal kullanıcı istekler arasında 0,5–1,5 sn bekler. Ölçümler nginx üzerinden, uçtan uca alınmıştır.\n"
    )

    if indeksli:
        s.append("## Ölçekleme\n")
        s.append(
            "| Eşzamanlı kullanıcı | İstek/sn | Medyan | p95 | p99 | Hata | Eşikler |"
        )
        s.append("|---:|---:|---:|---:|---:|---:|:---:|")
        for v, o in indeksli:
            s.append(
                f"| {v} | {o['istek_sn']:.1f} | {o['p50']:.0f} ms | {o['p95']:.0f} ms | {o['p99']:.0f} ms | "
                f"%{o['hata']:.2f} | {'✓' if o['esikler'] else '✗'} |"
            )
        s.append(
            "\nEşikler: hata oranı < %1, tüm isteklerin p95'i < 1000 ms, talep kuyruğunun p95'i < 1500 ms.\n"
        )
        if "olcekleme.png" in resimler:
            s.append("![Ölçekleme](olcekleme.png)\n")

        enbuyuk = veri[f"indeksli-{indeksli[-1][0]}"]
        s.append(f"## İşlem bazında ({indeksli[-1][0]} eşzamanlı kullanıcı)\n")
        s.append("| İşlem | Medyan | p95 | p99 |")
        s.append("|---|---:|---:|---:|")
        for t, ad in TURLER:
            if tur_p95(enbuyuk, t) is None:
                continue
            s.append(
                f"| {ad} | {m(enbuyuk, f'islem{{tur:{t}}}', 'med'):.0f} ms | {tur_p95(enbuyuk, t):.0f} ms | "
                f"{m(enbuyuk, f'islem{{tur:{t}}}', 'p(99)'):.0f} ms |"
            )
        s.append("")

    if karsilastirma:
        (_, a), (_, b) = karsilastirma
        oa, ob = ozet(a), ozet(b)
        s.append("## Performans indekslerinin etkisi (100 eşzamanlı kullanıcı)\n")
        s.append(
            "Aynı veri ve aynı yük; tek fark talep tablosundaki 4 indeksin (`TenantId+CreatedAt`, `TenantId+Status`, "
            "`AssigneeId`, `ReporterId`) olup olmaması.\n"
        )
        s.append("| İşlem | İndekssiz p95 | İndeksli p95 | İyileşme |")
        s.append("|---|---:|---:|---:|")
        for t, ad in TURLER:
            pa, pb = tur_p95(a, t), tur_p95(b, t)
            if pa is None or pb is None:
                continue
            kat = pb / pa if pa else 0
            s.append(f"| {ad} | {pb:.0f} ms | {pa:.0f} ms | {kat:.1f}× |")
        s.append(
            f"| **Tümü** | **{ob['p95']:.0f} ms** | **{oa['p95']:.0f} ms** | **{(ob['p95'] / oa['p95'] if oa['p95'] else 0):.1f}×** |"
        )
        s.append(
            f"\nİstek/sn: indekssiz {ob['istek_sn']:.1f} → indeksli {oa['istek_sn']:.1f}.\n"
        )
        if "indeks-karsilastirma.png" in resimler:
            s.append("![İndeks karşılaştırması](indeks-karsilastirma.png)\n")

    if os.path.exists(os.path.join(klasor, "sorgu-plani.txt")):
        s.append(
            "Sorgu planları (EXPLAIN ANALYZE): [sorgu-plani.txt](sorgu-plani.txt)\n"
        )

    with open(os.path.join(klasor, "RAPOR.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(s))
    print("\n".join(s))


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "loadtest/sonuc")
