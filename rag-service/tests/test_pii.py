"""KVKK veri kalkanı: hassas veri modele, indekse ve cevaba gitmez."""

import pytest
from conftest import ANKA

import pii
from retrieval import chunk_article
from tickets import ticket_text


def test_tc_maskelenir():
    assert pii.mask("TC: 10000000146") == "TC: •••••••••46"


def test_rastgele_sayi_dokunulmaz():
    assert pii.mask("Sipariş 12345678901") == "Sipariş 12345678901"


def test_kart_ve_iban():
    out = pii.mask("kart 4111 1111 1111 1111, IBAN TR33 0006 1005 1978 6457 8413 26")
    assert "4111 1111" not in out and "•••• 1111" in out
    assert "TR•• •••• •••• •••• •••• 1326" in out


def test_sifre_ve_yanlis_pozitif():
    assert pii.mask("şifre: Yaz2024!") == "şifre: [gizlendi]"
    assert pii.mask("şifremi unuttum") == "şifremi unuttum"
    assert pii.mask("şifrem çalışmıyor") == "şifrem çalışmıyor"


@pytest.mark.parametrize("text", [
    "Yönetici şifresi gerekmez.", "Kullanıcı adı ya da şifre yanlıştır. Portaldan yenileyin.", "Şifrem neden çalışmıyor?", "(Wi-Fi şifresi değişti).",
    "Şifre 180 günde bir değiştirilir.", "Parola 128 karakter olabilir.", "Yeni şifre belirleyin...",
    "Yeni şifre e-postayla gelir.", "Misafir şifresi Wi-Fi ekranında yazar.",
])  # fmt: skip
def test_zararsiz_cumle_gizlenmez(text):
    assert pii.mask(text) == text


@pytest.mark.parametrize(("text", "secret"), [
    ("şifrem Abc123.", "Abc123"), ("şifre Yaz2024! çalışmıyor", "Yaz2024"), ("parola gizli.kelime", "gizli.kelime"), ("yönetici şifresi 'Delta-Root'.", "Delta-Root"),
    ("şifre: gerekmez.", "gerekmez"), ("pin 482913", "482913"), ("PIN kodu 180", "180"), ("şifre de Kedi_99", "Kedi_99"), ("şifrem Kedicik!", "Kedicik"),
    ("şifrem e-posta123", "posta123"), ("şifre wi-fi!2024", "2024"),
])  # fmt: skip
def test_gercek_sifre_gizlenir(text, secret):
    assert secret not in pii.mask(text)


def test_makale_indeksine_girmez():
    chunks = chunk_article("Kart sorunu", "Kullanıcı 4111111111111111 kartını yazmış. Çözüm: ...")
    assert all("4111111111111111" not in c for c in chunks)


def test_talep_embedding_metni():
    assert "10000000146" not in ticket_text("VPN", "TC 10000000146 ile giriş")


def test_asistan_soruyu_maskeler(rag):
    r = rag.post("/ask", json={"tenant_id": ANKA, "question": "VPN bağlanmıyor şifre: Gizli123"})
    assert r.status_code == 200
    assert "Gizli123" not in r.text
