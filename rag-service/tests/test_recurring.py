"""Kümeleme: sabit vektörlerle (Ollama gerekmez)."""

from datetime import UTC, datetime, timedelta

import numpy as np

import recurring as rc

NOW = datetime(2026, 12, 22, 12, tzinfo=UTC)


def fake_vectors(sizes, noise=0, dim=32, spread=0.15, seed=1):
    rng = np.random.default_rng(seed)
    rows = [np.eye(dim)[k] + rng.normal(0, spread / 3, dim) for k, n in enumerate(sizes) for _ in range(n)]
    rows += [np.eye(dim)[len(sizes) + k] for k in range(noise)]
    v = np.array(rows, dtype=np.float32)
    return v / np.linalg.norm(v, axis=1, keepdims=True)


def item(i, title="VPN 809 hatası", desc="Evden bağlanamıyorum", **k):
    return rc.Item(str(i), title, desc, **k)


def test_kumeler_bulunur_gurultu_disarida_kalir():
    groups = rc.agglomerate(fake_vectors([6, 5, 4], noise=5), 0.64)
    assert [len(g) for g in groups if len(g) >= 4] == [6, 5, 4]
    assert groups[0] == list(range(6))
    assert sum(len(g) == 1 for g in groups) == 5
    assert sorted(i for g in groups for i in g) == list(range(20))  # her talep tam bir grupta


def test_ortalama_baglanti_zincirleme_yapmaz():
    # a~b, b~c benzer ama a ile c uzak: tek bağlantı üçünü birleştirirdi
    ang = np.radians([0, 40, 80])
    v = np.stack([np.cos(ang), np.sin(ang)], axis=1)
    assert max(len(g) for g in rc.agglomerate(v, 0.7)) == 2


def test_bos_ve_tek_talep():
    assert rc.agglomerate(np.zeros((0, 4)), 0.6) == []
    assert rc.agglomerate(np.eye(1), 0.6) == [[0]]


def test_kelime_vektorleri_ollamasiz_kumeler():
    texts = [f"VPN 809 hatası\nEvden bağlanamıyorum {w}" for w in ("sabah", "akşam", "yine", "hep")]
    texts += ["Yazıcı kağıt sıkıştırıyor", "Kulaklık talebi", "Toplantı odası rezervasyonu"]
    groups = rc.agglomerate(rc.keyword_vectors(texts), 0.16)
    assert groups[0] == [0, 1, 2, 3] and len(groups) == 4


def test_kume_kimligi_uye_cogunluguyla_korunur():
    known = {"k1": {"a", "b", "c", "d"}, "k2": {"x", "y", "z", "w"}}
    assert rc.match_known([{"a", "b", "c", "e", "f"}, {"x", "q", "r", "s"}], known) == ["k1", None]
    # aynı eski küme iki yeni kümeye birden verilmez
    assert rc.match_known([{"a", "b"}, {"c", "d"}], known).count("k1") == 1


def test_istatistikler():
    items = [
        item(1, reporter="u1", department="Satış", created=NOW - timedelta(days=1), resolved=NOW - timedelta(hours=20), note="VPN istemcisi güncellendi."),
        item(2, reporter="u2", department="Depo", created=NOW - timedelta(days=2), resolved=NOW - timedelta(hours=40), note="VPN istemcisi güncellendi"),
        item(3, reporter="u2", created=NOW - timedelta(days=9), note="Modem yeniden başlatıldı."),
    ]
    d = rc.describe(items, NOW)
    assert (d["count"], d["people"], d["departments"]) == (3, 2, ["Depo", "Satış"])
    assert (d["this_week"], d["last_week"], d["trend"]) == (2, 1, "up")
    assert d["avg_resolution_hours"] == 6.0
    assert d["common_steps"][0]["count"] == 2


def test_model_basligi_denetlenir():
    items = [item(i) for i in range(4)]
    assert rc.accept_title('Başlık: "VPN 809 hatası"', items) == "VPN 809 hatası"
    assert rc.accept_title("Yazıcı toner sorunu", items) is None  # taleplerde geçmiyor
    assert rc.accept_title("VPN 812 hatası", items) is None  # uydurma hata kodu
    assert rc.accept_title("VPN 809 hatısa", items) is None  # harf hatası
    assert rc.accept_title("", items) is None


def test_anahtar_kelime_basligi():
    items = [item(1, "VPN 809 hatası - Kat 2"), item(2, "vpn hata 809"), item(3, "VPN'de 809 hatası, yardım")]
    t = rc.keyword_title(items, "yedek")
    assert "VPN" in t and "809" in t
    assert rc.keyword_title([item(1, "Mouse talebi"), item(2, "Klavye bozuk"), item(3, "Ekran karardı")], "Mouse talebi") == "Mouse talebi"


def test_baslik_ve_modele_giden_metin_maskelenir():
    items = [item(1, "VPN hatası şifrem: Gizli123!", "TC 10000000146")]
    text = rc.title_input(items)
    assert "Gizli123" not in text and "10000000146" not in text


SRC = [
    {"type": "ticket", "id": "t1", "text": "Sunucu adresi eski kalmıştı, vpn.anka.com.tr olarak düzeltildi."},
    {"type": "article", "id": "a1", "text": "Anka Connect uygulamasını kapatıp açın."},
]


def test_oneri_kaynaksiz_ya_da_dayanaksizsa_atilir():
    good = {"root_cause": "Sunucu adresi eski kalmıştı.", "workaround": "Sunucu adresi vpn.anka.com.tr olarak düzeltildi.", "sources": [1]}
    r = rc.check_suggestion(good, SRC)
    assert r["root_cause"] and r["sources"] == [{"type": "ticket", "id": "t1"}]
    assert rc.check_suggestion({**good, "sources": []}, SRC) is None
    # Çözüm yerine şikâyetin tekrarı: öneri değildir
    assert rc.check_suggestion(good, SRC, [good["workaround"]]) is None
    assert rc.check_suggestion({**good, "workaround": "Bağlantı yok (acil)\n" + good["workaround"]}, SRC, ["Bağlantı yok (acil)"]) == r
    assert rc.check_suggestion({**good, "sources": [7]}, SRC) is None
    assert rc.check_suggestion({**good, "workaround": "Modemin fabrika ayarlarına dönün, kabloyu değiştirin."}, SRC) is None
    assert rc.check_suggestion({**good, "workaround": "Sunucu adresi 10.0.0.99 olarak düzeltildi."}, SRC) is None
    # kök neden uydurmaysa sadece o boş kalır
    assert rc.check_suggestion({**good, "root_cause": "Fiber hat kazı yüzünden koptu."}, SRC)["root_cause"] is None


def test_ayni_cumle_farkli_hata_kodu_ayri_sorundur():
    import numpy as np

    import recurring

    items = [recurring.Item(str(i), f"VPN hata {k}", category="Ağ") for i, k in enumerate(["809", "809", "691", "691"])]
    vecs = np.ones((4, 4), dtype=np.float32) / 2  # anlamca birebir aynı
    assert len(recurring.agglomerate(vecs, 0.9)) == 1
    assert sorted(recurring.agglomerate(vecs, 0.9, recurring.pair_similarity(vecs, items))) == [[0, 1], [2, 3]]


def test_haftalik_artis_ve_kanit():
    from datetime import UTC, datetime, timedelta

    import recurring

    now = datetime(2026, 12, 25, tzinfo=UTC)
    items = [recurring.Item(str(i), "VPN hata 809", created=now - timedelta(days=d), category="Ağ") for i, d in enumerate([1, 2, 3, 4, 10, 17])]
    d = recurring.describe(items, now)
    assert d["weekly"][-3:] == [1, 1, 4] and d["spike"] == 4.0
    assert d["evidence"]["error_codes"] == [{"code": "809", "count": 6}] and "vpn" in d["evidence"]["common_terms"]
    assert recurring.spike([0, 0, 0, 9]) is None  # yeni sorun: karşılaştıracak geçmiş yok
