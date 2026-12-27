import summary as s

ARGS = (["Tarih: Kasım 2026", "Departman: Muhasebe"], 12, "count", None, [{"key": "Yazıcı", "count": 8, "value": None}, {"key": "VPN", "count": 4, "value": None}])


def test_dogru_ozet_kabul_edilir():
    assert s.accept("Kasım 2026'da Muhasebe'de 12 talep açıldı. Yazıcı 8 taleple ilk sırada.", *ARGS)


def test_uydurma_sayi_reddedilir():
    for t in (
        "Muhasebe'de 13 talep açıldı, Yazıcı 8 talep.",
        "Muhasebe'de 12 talep açıldı, bunların %67'si Yazıcı.",
        "Muhasebe'de 12 talep açıldı, yarısı Yazıcı.",
        "Muhasebe'de 12 talep açıldı, üç tanesi acil.",
    ):
        assert s.accept(t, *ARGS) is None, t


def test_grup_sayilari_karistirilamaz():
    assert s.accept("Kasım 2026'da Muhasebe'de 12 talep var: Yazıcı 4 talep, VPN 8 talep.", *ARGS) is None
    assert s.accept("Kasım 2026'da Muhasebe'de 12 talep var: Yazıcı 8 talep, VPN 4 talep.", *ARGS)


def test_sablon_her_zaman_kendi_denetiminden_gecer():
    assert s.accept(s.template(*ARGS), *ARGS)
    avg = (["Durum: Çözülen"], 40, "avg_resolution_hours", 6.35, [{"key": "Ağ/VPN", "count": 25, "value": 4.5}])
    assert s.template(*ARGS) == "Kasım 2026, Departman: Muhasebe: 12 talep. En çok: Yazıcı (8 talep), VPN (4 talep)."
    assert "6,35 saat" in s.template(*avg) and s.accept(s.template(*avg), *avg)
    assert "bulunamadı" in s.template([], 0, "count", None, [])


def test_kapsam_disi_kelime_ve_eksik_suzgec_reddedilir():
    assert s.accept("Muhasebe'de Kasım 2026'da 12 talep geldi; sebebi eski sunucular ve yetersiz eğitim.", *ARGS) is None
    assert s.accept("Toplam 12 talep geldi. En çok Yazıcı (8) ve VPN (4).", *ARGS) is None  # hangi dönem, hangi departman?


def test_group_kind_is_not_mixed_up():
    args = (["Tarih: Bu yıl"], 50, "count", None, [{"key": "Satış", "count": 30}, {"key": "Depo", "count": 20}], "department")
    assert "Departmana göre en çok: Satış (30 talep)" in s.template(*args)
    assert s.accept("Bu yıl 50 talep geldi. En çok talep Satış (30) ve Depo (20) departmanlarından.", *args)
    assert s.accept("Bu yıl 50 talep geldi. En çok talep Satış (30) ve Depo (20) kategorilerinde.", *args) is None


def test_uydurma_iliski_reddedilir():
    args = (["Tarih: Geçen ay", "SLA aşıldı", "Departman: Muhasebe"], 12, "count", None, [])
    assert s.accept("Geçen ay SLA aşıldıktan sonra Muhasebe departmanından 12 talep geldi.", *args) is None
    assert s.accept("Geçen ay Muhasebe departmanında SLA'yı aşan 12 talep var.", *args)
