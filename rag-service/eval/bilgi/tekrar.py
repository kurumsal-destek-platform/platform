"""Tekrarlayan sorun ayrımı: cümle olarak benzeyen ama kodu ya da konusu farklı sorunlar (SENTETİK talepler).

    python eval/bilgi/tekrar.py
Aynı talepler önce yalnızca anlam benzerliğiyle, sonra kod ve kategori işaretleriyle kümelenir.
"""

import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.environ.get("RAG_KOD", os.path.join(HERE, "..", "..")), os.path.join(HERE, "..")]
import calibrate  # noqa: E402
import main  # noqa: E402
import recurring  # noqa: E402

# (küme, kategori, başlık, açıklama); küme None: hiçbir gruba girmemesi gereken tekil talep
ORNEKLER = [
    ("vpn-809", "Ağ", "VPN hata 809", "Evden bağlanırken 809 hatası alıyorum."),
    ("vpn-809", "Ağ", "VPN bağlanmıyor", "Bağlanırken hata 809 veriyor."),
    ("vpn-809", "Diğer", "VPN 809 hatası", "Bu sabahtan beri VPN hata 809."),
    ("vpn-809", "Ağ", "Uzaktan bağlantı 809 hatası", "VPN açılmıyor, hata 809."),
    ("vpn-691", "Ağ", "VPN hata 691", "Evden bağlanırken 691 hatası alıyorum."),
    ("vpn-691", "Ağ", "VPN bağlanmıyor", "Bağlanırken hata 691 veriyor."),
    ("vpn-691", "Ağ", "VPN 691 hatası", "Dünden beri VPN hata 691."),
    ("vpn-691", "Hesap", "Uzaktan bağlantı 691 hatası", "VPN açılmıyor, hata 691."),
    ("erp-1042", "ERP", "ERP-1042 hatası", "Sipariş girerken ERP-1042 çıkıyor."),
    ("erp-1042", "ERP", "Siparişte hata", "Kaydederken ERP-1042 uyarısı geliyor."),
    ("erp-1042", "ERP", "ERP sipariş kaydı ERP-1042", "Sipariş ekranı ERP-1042 veriyor."),
    ("erp-1042", "ERP", "ERP hata veriyor", "Sipariş kaydında ERP-1042."),
    ("erp-3307", "ERP", "ERP-3307 hatası", "Rapor alırken ERP-3307 çıkıyor."),
    ("erp-3307", "ERP", "Raporda hata", "Rapor çalıştırırken ERP-3307 uyarısı geliyor."),
    ("erp-3307", "ERP", "ERP rapor ERP-3307", "Rapor ekranı ERP-3307 veriyor."),
    ("erp-3307", "ERP", "ERP hata veriyor", "Satış raporunda ERP-3307."),
    ("yazici", "Donanım", "Yazıcı kağıt sıkıştırıyor", "Kat 3 yazıcısı kağıdı sıkıştırıyor."),
    ("yazici", "Donanım", "Yazıcıda kağıt sıkışması", "Her çıktıda kağıt sıkışıyor."),
    ("yazici", "Donanım", "Kağıt sıkıştı yine", "Kattaki yazıcı kağıt sıkıştırdı."),
    ("yazici", "Diğer", "Yazıcı sürekli kağıt sıkıştırıyor", "Çıktı alamıyoruz, kağıt sıkışıyor."),
    (None, "Donanım", "Yazıcı toneri bitti", "Kat 2 yazıcısının toneri bitmiş."),
    (None, "Ağ", "Toplantı odasında internet yok", "3. kattaki toplantı odasında kablosuz ağ çekmiyor."),
    (None, "Hesap", "Şifremi unuttum", "Portal şifremi hatırlamıyorum."),
    (None, "Donanım", "Klavye tuşu çalışmıyor", "Dizüstünün A tuşu basmıyor."),
]


def main_():
    items = [recurring.Item(str(i), t, d, category=k) for i, (_, k, t, d) in enumerate(ORNEKLER)]
    truth = [x[0] for x in ORNEKLER]
    vecs = main.embed([i.text for i in items])
    for ad, sim in (("yalnızca anlam", None), ("anlam + kod + kategori", recurring.pair_similarity(vecs, items))):
        s = calibrate.pair_scores(recurring.agglomerate(vecs, main.RECUR_THRESHOLD, sim), truth)
        print(f"{ad:<24} küme {s['clusters']} · kesinlik {s['precision']:.3f} · duyarlılık {s['recall']:.3f} · F1 {s['f1']:.3f} · tekil doğru {s['noise_ok']}/{s['noise']}")
    # Mevcut ölçüm kümesinde gerileme olmamalı
    old, t = calibrate.load()
    v = main.embed([i.text for i in old])
    for ad, sim in (("mevcut küme, anlam", None), ("mevcut küme, işaretli", recurring.pair_similarity(v, old))):
        s = calibrate.pair_scores(recurring.agglomerate(v, main.RECUR_THRESHOLD, sim), t)
        print(f"{ad:<24} kesinlik {s['precision']:.3f} · duyarlılık {s['recall']:.3f} · F1 {s['f1']:.3f} · tekil doğru {s['noise_ok']}/{s['noise']}")


if __name__ == "__main__":
    main_()
