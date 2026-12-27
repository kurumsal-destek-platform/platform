"""Model kuyruğu ve kısa ömürlü önbellek (yük altında dayanıklılık).

- ModelGate: Ollama'ya aynı anda en fazla N çağrı gider, gerisi sırada bekler. Embedding (kısa iş) dil modelinin
  (uzun iş) önüne geçer; böylece arama, sıradaki cevap üretimlerini beklemez. Sıra çok uzarsa ModelBusy fırlatılır:
  çağıranlar bunu "Ollama'ya ulaşılamadı" ile aynı sayar ve kelime aramasına / şablona düşer.
- TtlCache: aynı soru 5 dakika içinde tekrar gelirse model yeniden çağrılmaz. Anahtara firma kimliği MUTLAKA girer.
"""

import threading
import time
from collections import OrderedDict
from collections.abc import Hashable
from contextlib import contextmanager
from typing import Any

import httpx


class ModelBusy(httpx.TimeoutException):
    """Model sırası doldu. httpx hatası olduğu için mevcut güvenli mod yolları aynen çalışır."""


class ModelGate:
    def __init__(self, slots: int = 2):
        self.slots = max(1, slots)
        self._cond = threading.Condition()
        self._running = 0
        self._waiting: list[tuple[int, int]] = []  # (öncelik, sıra no); küçük olan önce
        self._seq = 0
        self.peak = 0
        self.rejected = 0

    @contextmanager
    def slot(self, priority: int = 1, timeout: float = 20):
        """priority 0 = embedding, 1 = dil modeli. Aynı öncelikte ilk gelen önce girer."""
        deadline = time.monotonic() + timeout
        with self._cond:
            self._seq += 1
            me = (priority, self._seq)
            self._waiting.append(me)
            try:
                while self._running >= self.slots or min(self._waiting) != me:
                    left = deadline - time.monotonic()
                    if left <= 0:
                        self.rejected += 1
                        raise ModelBusy(f"model sırası {timeout:g} saniyede boşalmadı")
                    self._cond.wait(left)
                self._running += 1
                self.peak = max(self.peak, self._running)
            finally:
                self._waiting.remove(me)
                self._cond.notify_all()
        try:
            yield
        finally:
            with self._cond:
                self._running -= 1
                self._cond.notify_all()

    def stats(self) -> dict:
        with self._cond:
            return {
                "slots": self.slots,
                "running": self._running,
                "waiting": len(self._waiting),
                "peak": self.peak,
                "rejected": self.rejected,
            }


class TtlCache:
    def __init__(self, ttl: float, max_items: int = 500):
        self.ttl, self.max_items = ttl, max_items
        self._data: OrderedDict[Hashable, tuple[float, Any]] = OrderedDict()
        self._lock = threading.Lock()

    def get(self, key: Hashable) -> Any | None:
        with self._lock:
            hit = self._data.get(key)
            if hit is None:
                return None
            if time.monotonic() - hit[0] > self.ttl:
                del self._data[key]
                return None
            return hit[1]

    def put(self, key: Hashable, value: Any) -> None:
        with self._lock:
            self._data[key] = (time.monotonic(), value)
            self._data.move_to_end(key)
            while len(self._data) > self.max_items:
                self._data.popitem(last=False)

    def clear(self) -> None:
        with self._lock:
            self._data.clear()
