from datetime import UTC, date, datetime

import pytest

import nlquery as nl

NOW = datetime(2026, 12, 22, 9, tzinfo=UTC)  # Salı
CATS = ["Ağ/VPN", "Yazılım/Lisans", "E-posta", "Diğer", "Erişim/Hesap", "Donanım"]
DEPS = ["Muhasebe", "İnsan Kaynakları", "Satış", "Lojistik"]
PEOPLE = [nl.Person("p1", "Ali Demir"), nl.Person("p2", "Selin Arslan"), nl.Person("p3", "Can Ak"), nl.Person("p4", "Can Su")]


def parse(q, now=NOW):
    return nl.parse(q, now, CATS, DEPS, PEOPLE)


@pytest.mark.parametrize(
    ("q", "a", "b"),
    [
        ("geçen ay", (2026, 11, 1), (2026, 12, 1)),
        ("bu hafta", (2026, 12, 21), (2026, 12, 23)),
        ("geçen haftaki", (2026, 12, 14), (2026, 12, 21)),
        ("son 10 gün", (2026, 12, 13), (2026, 12, 23)),
        ("son on günde", (2026, 12, 13), (2026, 12, 23)),
        ("Kasım'da", (2026, 11, 1), (2026, 12, 1)),
        ("aralığın", (2026, 12, 1), (2027, 1, 1)),
        ("ocakta", (2026, 1, 1), (2026, 2, 1)),
        ("Kasım 2025", (2025, 11, 1), (2025, 12, 1)),
        ("3-7 Aralık", (2026, 12, 3), (2026, 12, 8)),
        ("28 Kasım ile 3 Aralık arasında", (2026, 11, 28), (2026, 12, 4)),
        ("15.11.2026", (2026, 11, 15), (2026, 11, 16)),
        ("geçen yıl", (2025, 1, 1), (2026, 1, 1)),
    ],
)
def test_tarihler(q, a, b):
    got = nl.parse_dates(nl._Text(q), date(2026, 12, 22))
    assert got is not None and got[:2] == (date(*a), date(*b))


def test_gecersiz_tarih_cokertmez():
    assert nl.parse_dates(nl._Text("31.02.2026"), date(2026, 12, 22)) is None
    assert nl.parse_dates(nl._Text("32 aralık"), date(2026, 12, 22)) is None


def test_ay_sonu_ve_yil_basi():
    assert nl.parse_dates(nl._Text("geçen ay"), date(2027, 1, 5))[:2] == (date(2026, 12, 1), date(2027, 1, 1))
    assert nl.parse_dates(nl._Text("son 1 ay"), date(2026, 3, 31))[0] == date(2026, 3, 1)
    assert nl.parse_dates(nl._Text("aralık"), date(2027, 1, 5))[0] == date(2026, 12, 1)


def test_gun_siniri_turkiye_saatine_gore():
    # UTC 21 Aralık 22:30 = Türkiye'de 22 Aralık 01:30
    p = parse("bugün açılan talepler", datetime(2026, 12, 21, 22, 30, tzinfo=UTC))
    assert p.filter()["created_from"] == "2026-12-21T21:00:00Z"


def test_yazim_hatasi_ve_ek_toleransi():
    assert parse("muhasbe talepleri").department == ["Muhasebe"]
    assert parse("lojistikten gelenler").department == ["Lojistik"]
    assert parse("satın alma talepleri").department == []  # satın ≠ satış


def test_haric_tutma():
    assert parse("muhasebe hariç açık talepler").department == ["İnsan Kaynakları", "Satış", "Lojistik"]


def test_kisi_rolu_ve_belirsiz_isim():
    assert parse("Ali'nin çözdüğü talepler").assignee == "p1"
    assert parse("Selin'in açtığı talepler").reporter == "p2"
    p = parse("Can'ın talepleri")  # iki Can var: tahmin edilmez
    assert p.assignee is None and p.reporter is None and "can" in p.ignored


def test_olumsuz_sla_yanlis_anlasilmaz():
    p = parse("SLA'yı aşmayan talepler")
    assert p.sla_breached is False and p.confidence < 0.5


def test_bos_tarih_alani_yazilmaz():
    # backend null tarihte ayrıştırma hatası verip kurallara düşer
    f = parse("açık VPN talepleri").filter()
    assert "created_from" not in f and "assignee" not in f


def test_model_cikti_denetimi():
    assert nl.valid_model_output({"category": "Donanım"}, CATS)
    for bad in ({"category": "Uzay"}, {"category": ["Donanım"]}, {}, [], "Donanım", None):
        assert not nl.valid_model_output(bad, CATS)


def test_model_kuralin_buldugunu_ezemez():
    p = parse("VPN talepleri")
    assert nl.apply_guess(p, "Donanım") is False and p.category == ["Ağ/VPN"]


def test_tahmin_etiketlenir_ve_guveni_dusurur():
    p = parse("photoshop isteyenlerin talepleri")
    assert p.ignored == ["photoshop", "isteyenlerin"]
    assert nl.apply_guess(p, None) is False
    assert nl.apply_guess(p, "Yazılım/Lisans") and p.chips["category"].endswith("(tahmin)")
    assert 0.5 <= p.confidence < 0.95


def test_cozum_suresi_sorusu_durum_filtresi_degildir():
    p = parse("donanım talepleri kaç saatte kapanıyor")
    assert p.metric == "avg_resolution_hours" and p.status == []
