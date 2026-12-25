"""Servis anahtarı zorunluluğu: ağdaki biri RAG'a doğrudan istek atıp firma verisi çekemesin."""

from conftest import ANKA
from conftest import TEST_KEY
from fastapi.testclient import TestClient

import main


def test_anahtarsiz_istek_reddedilir(rag):
    r = TestClient(main.app).post("/search", json={"tenant_id": ANKA, "query": "vpn"})
    assert r.status_code == 401


def test_yanlis_anahtar_reddedilir(rag):
    r = TestClient(main.app, headers={"x-internal-key": TEST_KEY + "x"}).post(
        "/search", json={"tenant_id": ANKA, "query": "vpn"}
    )
    assert r.status_code == 401


def test_anahtar_tanimsizsa_servis_kapali(rag, monkeypatch):
    monkeypatch.setattr(main, "INTERNAL_API_KEY", "")
    assert (
        rag.post("/search", json={"tenant_id": ANKA, "query": "vpn"}).status_code
        == 503
    )


def test_saglik_kontrolu_acik(rag):
    assert TestClient(main.app).get("/health").status_code == 200
