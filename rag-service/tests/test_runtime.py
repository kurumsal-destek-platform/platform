import threading
import time

import httpx
import pytest

from runtime import ModelBusy, ModelGate, TtlCache


def test_ayni_anda_en_fazla_iki_model_cagrisi():
    gate, done = ModelGate(2), []

    def work(i):
        with gate.slot(timeout=10):
            time.sleep(0.02)
        done.append(i)

    ts = [threading.Thread(target=work, args=(i,)) for i in range(20)]
    [t.start() for t in ts]
    [t.join() for t in ts]
    assert len(done) == 20 and gate.peak == 2 and gate.stats()["running"] == 0


def test_sira_dolarsa_guvenli_moda_dusuren_hata():
    gate = ModelGate(1)
    with gate.slot(), pytest.raises(httpx.HTTPError) as e, gate.slot(timeout=0.05):
        pass
    assert isinstance(e.value, ModelBusy) and gate.rejected == 1
    with gate.slot(timeout=0.05):  # hata sonrası sıra tıkanmaz
        pass


def test_embedding_dil_modelinin_onune_gecer():
    gate, order = ModelGate(1), []

    def work(name, priority):
        with gate.slot(priority=priority, timeout=5):
            order.append(name)

    with gate.slot():
        a = threading.Thread(target=work, args=("llm", 1))
        a.start()
        time.sleep(0.05)
        b = threading.Thread(target=work, args=("embed", 0))
        b.start()
        time.sleep(0.05)
    a.join()
    b.join()
    assert order == ["embed", "llm"]


def test_onbellek_suresi_dolar_ve_tasmaz():
    c = TtlCache(ttl=0.05, max_items=2)
    for i in range(3):
        c.put(i, i)
    assert c.get(0) is None and c.get(2) == 2
    time.sleep(0.08)
    assert c.get(2) is None
