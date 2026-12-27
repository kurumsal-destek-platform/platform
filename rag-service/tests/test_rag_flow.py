"""Uçtan uca cevap akışı (veritabanı ve Ollama olmadan): regresyon senaryoları."""

import json

import httpx
import pytest
from conftest import ANKA, MAVI

import main
from retrieval import KeywordIndex

DOCS = {
    ANKA: [
        ("d1", "VPN kurulumu", "VPN sunucu adresi vpn.anka.example olmalı.\nHata 809 için 500 portunu açın.", {}),
        ("d2", "Yeni şifre kuralı", "Şifre en az 14 karakter olmalıdır.", {}),
        ("d3", "Eski şifre kuralı", "Şifre en az 8 karakter olmalıdır.", {}),
        ("t1", "Plotter çizimi yarıda bırakıyor", "Uygulanan çözüm: Plotter çizimi görüntü olarak yazdırıldı.",
         {"source_type": "ticket", "access_scope": "support"}),
        ("d4", "El kitabı", "Toner deposu zemin kattadır.",
         {"source_type": "document", "document_name": "el-kitabi.pdf", "page": 12, "section": "El kitabı > Toner", "document_id": "x"}),
    ],
    MAVI: [("m1", "Mavi sunucu odası", "Sunucu odası kart şifresi güvenlik amirindedir.", {})],
}  # fmt: skip


@pytest.fixture
def rag2(rag, monkeypatch):
    # Kelime puanı küçük derlemde düşük kalır; konu dışı belgelerle gerçekçi boyuta getirilir
    filler = [(f"x{i}", w, f"{w} hakkında genel bilgi.", {}) for i, w in enumerate(["Kargo", "Yemekhane", "Otopark", "Servis", "Bordro", "Seyahat", "Klima", "Arşiv", "Temizlik"])]

    def sync(tid, force=False):
        st = main.state(tid)
        st.meta = {
            f"{i}:0": {"article_id": i, "title": t, "content": f"{t}\n{b}", "n": 0, "source_type": "article", "access_scope": "everyone",
                       "section": None, "page": None, "document_id": None, "document_name": None, "updated": None, **x}
            for i, t, b, x in DOCS.get(tid, []) + filler
        }  # fmt: skip
        st.kw = KeywordIndex.build([(k, m["content"]) for k, m in st.meta.items()])
        st.version = "v1"

    def vectors(tid, q, limit=20, scope="support"):
        return {cid: 0.35 + 0.4 * cov for cid, (_, cov) in main.state(tid).kw.search(q).items()}

    monkeypatch.setattr(main, "sync_tenant", sync)
    monkeypatch.setattr(main, "embed_queries", lambda tid, qs: ["v"] * len(qs))
    monkeypatch.setattr(main, "vector_scores", vectors)
    monkeypatch.setattr(main, "fill_vectors", lambda tid, qs, ids: dict.fromkeys(ids, 0.1))
    rag.calls = []

    def llm(reply):
        def chat(system, user, **k):
            rag.calls.append(user)
            if isinstance(reply, Exception):
                raise reply
            return json.dumps({"satirlar": []}) if k.get("schema") else reply

        monkeypatch.setattr(main, "chat", chat)

    rag.llm = llm
    rag.ask = lambda q, tid=ANKA, **k: rag.post("/ask", json={"tenant_id": tid, "question": q, **k}).json()
    return rag


def test_cevap_kaynak_ve_atif_ayri_alanlarda(rag2):
    rag2.llm("VPN sunucu adresi vpn.anka.example olmalı.")
    r = rag2.ask("VPN sunucu adresi nedir")
    assert r["outcome"] == "answered" and r["generated"] and "[" not in r["answer"]
    assert r["citations"] == [{"sentence": "VPN sunucu adresi vpn.anka.example olmalı.", "sources": [1]}]
    assert r["sources"][0]["number"] == 1 and r["sources"][0]["source_id"] == "d1"
    assert {"rerank", "generation", "total"} <= set(r["timings"])


def test_belge_kaynagi_sayfa_ve_bolum_tasir(rag2):
    rag2.llm("Toner deposu zemin kattadır.")
    s = rag2.ask("Toner deposu zemin katta mı")["sources"][0]
    assert (s["source_type"], s["document_name"], s["page"], s["section"]) == ("document", "el-kitabi.pdf", 12, "El kitabı > Toner")


def test_uydurma_cevap_gosterilmez(rag2):
    rag2.llm("VPN sunucu adresi vpn.uydurma-firma.example ve port 9999 olmalı.")
    r = rag2.ask("VPN sunucu adresi nedir")
    assert r["answered"] is False and r["outcome"] == "insufficient" and r["reason"] == "llm_no_info"
    assert "uydurma" not in json.dumps(r) and r["related_sources"][0]["source_id"] == "d1"


def test_celisen_kaynaklar_ikisi_de_gosterilir(rag2):
    rag2.llm("Şifre en az 8 karakter olmalıdır.")
    r = rag2.ask("Şifre en az kaç karakter olmalı")
    assert r["outcome"] == "conflict" and "14" in r["answer"] and "8" in r["answer"] and len(r["sources"]) == 2
    assert rag2.calls == []  # model birini seçmesin diye hiç sorulmaz


def test_bilinmeyen_hata_koduna_benzer_kodun_cozumu_verilmez(rag2):
    rag2.llm("Hata 809 için 500 portunu açın.")
    r = rag2.ask("VPN hata ANK-4711 kurulumu")
    assert r["answered"] is False


def test_talep_kaynagi_yalnizca_destek_ekibine(rag2):
    rag2.llm("Plotter çizimi görüntü olarak yazdırıldı.")
    assert rag2.ask("Plotter çizimi yarıda bırakıyor")["answered"] is False  # kapsam belirtilmezse en dar yetki
    r = rag2.ask("Plotter çizimi yarıda bırakıyor", scope="support")
    assert r["answered"] and r["sources"][0]["ticket_id"] == "t1"
    # Destek ekibinin cevabı önbellekten çalışana dönmez
    assert rag2.ask("Plotter çizimi yarıda bırakıyor")["answered"] is False
    assert rag2.post("/ask", json={"tenant_id": ANKA, "question": "x", "scope": "admin"}).status_code == 422


def test_makale_cevap_veriyorsa_talep_one_gecmez(rag2, monkeypatch):
    note = ("t2", "Toner deposu nerede", "Uygulanan çözüm: Toner deposu sorusu için yeni toner elden verildi.", {"source_type": "ticket", "access_scope": "support"})
    monkeypatch.setitem(DOCS, ANKA, [*DOCS[ANKA], note])
    rag2.llm("Toner deposu zemin kattadır.")
    r = rag2.ask("Toner deposu nerede", scope="support")
    assert [s["source_id"] for s in r["sources"]] == ["d4"] and len(rag2.calls) == 1


def test_onbellek_firmalar_arasinda_paylasilmaz(rag2):
    rag2.llm("Sunucu odası kart şifresi güvenlik amirindedir.")
    q = "Sunucu odası kart şifresi kimde"
    assert rag2.ask(q, MAVI)["answered"]
    again = rag2.ask(q, MAVI)
    assert again["cached"] is True
    assert "güvenlik amir" not in json.dumps(rag2.ask(q, ANKA), ensure_ascii=False)


def test_indeks_degisince_eski_cevap_donmez(rag2, monkeypatch):
    rag2.llm("VPN sunucu adresi vpn.anka.example olmalı.")
    rag2.ask("VPN sunucu adresi nedir")
    old = main.sync_tenant
    monkeypatch.setattr(main, "sync_tenant", lambda t, force=False: (old(t), setattr(main.state(t), "version", "v2")))
    assert "cached" not in rag2.ask("VPN sunucu adresi nedir")


def test_ollama_kapaliyken_makale_metni_gosterilir_ve_saklanmaz(rag2, monkeypatch):
    def off(*a, **k):
        raise httpx.ConnectError("kapalı")

    works = main.embed_queries
    monkeypatch.setattr(main, "embed_queries", off)
    rag2.llm(httpx.ConnectError("kapalı"))
    r = rag2.ask("VPN sunucu adresi nedir")
    monkeypatch.setattr(main, "embed_queries", works)
    assert r["outcome"] == "answered" and r["answer_mode"] == "extract" and r["degraded"] and r["mode"] == "keyword"
    rag2.llm("VPN sunucu adresi vpn.anka.example olmalı.")
    assert rag2.ask("VPN sunucu adresi nedir")["answer_mode"] == "generated"


def test_veritabani_yoksa_teknik_hata_bilgi_yok_ile_karismaz(rag, monkeypatch):
    def boom(*a, **k):
        raise main.psycopg.OperationalError("host=db password=gizli")

    monkeypatch.setattr(main, "sync_tenant", boom)
    r = rag.post("/ask", json={"tenant_id": ANKA, "question": "VPN"})
    assert r.status_code == 503 and r.json()["outcome"] == "error" and "gizli" not in r.text


def test_vektorle_bulunan_dogru_kaynak_ve_yazim_hatasi(rag2, monkeypatch):
    """Anlam araması açıkken: aday puanları RRF + yeniden sıralamayla birleşir."""
    monkeypatch.setattr(main, "vector_scores", lambda tid, q, limit=20, scope="support": {"d1:0": 0.7, "d4:0": 0.3, "t1:0": 0.9})
    r = main.search(ANKA, "vpnn sunucuu adersi", scope="everyone")
    assert r["mode"] == "hybrid" and r["hits"][0]["source_id"] == "d1" and r["hits"][0]["kw"] > 0.5
    assert all(h["source_id"] != "t1" for h in r["hits"])  # yetkisiz kaynak yüksek puanla da gelmez


def test_tenant_db_gecersiz_kimligi_baglanmadan_reddeder(monkeypatch):
    monkeypatch.setattr(main, "db", lambda: pytest.fail("bağlanmamalı"))
    with pytest.raises(ValueError), main.tenant_db("x'; DROP TABLE a; --"):
        pass


def test_arama_firma_kimligi_olmadan_calismaz():
    with pytest.raises(ValueError):
        main.search("", "vpn")


def _parts(monkeypatch, picks, near):
    """Konu → seçilen satır ve satır → konuya yakınlık sabitlenir; model ve vektör servisi gerekmez."""
    import numpy as np

    monkeypatch.setattr(main, "pick_answer", lambda part, *a: [{"sentence": x, "sources": [1]} for x in picks.get(part, [])])
    monkeypatch.setattr(main, "embed", lambda texts, **k: np.array([[1.0]] + [[near.get(t, 0.0)] for t in texts[1:]]))


def test_iki_konulu_sorunun_eksik_yarisi_tamamlanir(rag2, monkeypatch):
    toner = "Toner deposu zemin kattadır."
    _parts(monkeypatch, {"VPN sunucu adresi nedir": ["VPN sunucu adresi vpn.anka.example olmalı."], "toner deposu nerede": [toner]}, {toner: 0.7})
    rag2.llm("VPN sunucu adresi vpn.anka.example olmalı.")
    r = rag2.ask("VPN sunucu adresi nedir ve toner deposu nerede")
    # Cevaplanmış konu yinelenmez, eksik konu kaynağıyla eklenir
    assert r["answer"] == "VPN sunucu adresi vpn.anka.example olmalı.\n" + toner
    assert r["citations"][-1]["sentence"] == toner


def test_cevabi_olmayan_yari_ilgisiz_bilgiyle_dolmaz(rag2, monkeypatch):
    toner = "Toner deposu zemin kattadır."
    _parts(monkeypatch, {"maaş zammı ne kadar": [toner]}, {toner: 0.3})
    rag2.llm("VPN sunucu adresi vpn.anka.example olmalı.")
    assert rag2.ask("VPN sunucu adresi nedir ve maaş zammı ne kadar")["answer"] == "VPN sunucu adresi vpn.anka.example olmalı."


def test_tek_konulu_soruda_ek_cagri_yapilmaz(rag2, monkeypatch):
    monkeypatch.setattr(main, "missing_parts", lambda *a: pytest.fail("tek konulu soru parçalanmamalı"))
    rag2.llm("VPN sunucu adresi vpn.anka.example olmalı.")
    assert rag2.ask("VPN sunucu adresi nedir")["answered"]


def test_yarisi_cevapsiz_soru_butunuyle_reddedilmez(rag2, monkeypatch):
    toner = "Toner deposu zemin kattadır."
    rag2.llm(main.NO_INFO)
    whole = "maaş zammı ne kadar ve toner deposu nerede"
    monkeypatch.setattr(main, "chat", lambda system, user, **k: '{"satirlar": []}' if k.get("schema") else toner if user.endswith("Soru: toner deposu nerede") else main.NO_INFO)
    r = rag2.ask(whole)
    assert r["outcome"] == "answered" and r["answer"] == toner


def test_buyuk_harfle_baslayan_soru_kucuk_yazimiyla_da_aranir(rag2, monkeypatch):
    """Anlam modeli "Şifremi unuttum" yazımını makaleye uzak, "şifremi unuttum" yazımını yakın buluyordu."""
    asked = []

    def scores(tid, q, limit=20, scope="support"):
        asked.append(q)
        return {"d1:0": 0.8 if q == "şifremi unuttum" else 0.3}

    monkeypatch.setattr(main, "vector_scores", scores)
    hits = main.search(ANKA, "Şifremi unuttum", tickets=False)["hits"]
    assert {"Şifremi unuttum", "şifremi unuttum"} <= set(asked)
    assert hits[0]["vec"] == 0.8 and hits[0]["confident"]
