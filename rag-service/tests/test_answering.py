import answering
from answering import find_conflict, picked, repair_addresses, verify

VPN = "VPN kurulumu\nSunucu adresi tunel.ornek.example olmalı.\nHata 809 için UDP 500 ve 4500 portlarını açın."
SIFRE = "Şifre kuralları\nŞifre en az 14 karakter olmalıdır.\nŞifre 90 günde bir değiştirilir."


def test_her_cumle_kaynagina_baglanir():
    text, cites, dropped = verify("Sunucu adresi tunel.ornek.example olmalı. Şifre en az 14 karakter olmalıdır.", [VPN, SIFRE])
    assert dropped == 0 and [c["sources"] for c in cites] == [[1], [2]]
    assert "tunel.ornek.example" in text


def test_kaynakta_olmayan_adres_kod_ve_sayi_atilir():
    for bad in ("Sunucu adresi vpn.baska.example olmalı.", "Şifre en az 12 karakter olmalıdır.", "Hata 0x00000F3E için portları açın."):
        text, cites, dropped = verify(bad, [VPN, SIFRE])
        assert text == "" and cites == [] and dropped == 1, bad


def test_dayanaksiz_cumle_atilir_kalani_korunur():
    text, cites, dropped = verify("Şifre 90 günde bir değiştirilir. Kahve makinesi mutfakta duruyor.", [SIFRE])
    assert text == "Şifre 90 günde bir değiştirilir." and len(cites) == 1 and dropped == 1


def test_bir_harf_yanlis_adres_kaynaktakiyle_duzelir_belirsizse_dokunulmaz():
    assert repair_addresses("Adres tunnel.ornek.example", [VPN]) == "Adres tunel.ornek.example"
    two = ["a\nsrv1.ornek.example", "b\nsrv2.ornek.example"]
    assert repair_addresses("srv3.ornek.example", two) == "srv3.ornek.example"


def test_model_yalnizca_var_olan_satiri_secebilir():
    lines = answering.evidence_lines([VPN, SIFRE])
    assert [c["sentence"] for c in picked({"satirlar": [3, 99, 0, "x"]}, lines)] == ["Şifre en az 14 karakter olmalıdır."]
    for bad in (None, [], {}, {"satirlar": "1"}):
        assert picked(bad, lines) == []


def src(i, text):
    return {"source_id": str(i), "text": text}


def test_celiski_farkli_kaynaklardaki_farkli_deger():
    a, b = src(1, "Yeni\nŞifre en az 14 karakter olmalıdır."), src(2, "Eski\nŞifre en az 8 karakter olmalıdır.")
    c = find_conflict("Şifre en az kaç karakter olmalı?", [a, b])
    assert [x["source"] for x in c] == [0, 1]
    assert find_conflict("Şifre en az kaç karakter olmalı?", [a, src(2, "Kopya\nŞifre en az 14 karakter olmalıdır.")]) == []
    assert find_conflict("Şifre en az kaç karakter olmalı?", [a, src(1, "Aynı belge\nŞifre en az 8 karakter olmalıdır.")]) == []
    assert find_conflict("VPN neden açılmıyor?", [a, b]) == []  # soruyla ilgisiz çelişki gösterilmez
