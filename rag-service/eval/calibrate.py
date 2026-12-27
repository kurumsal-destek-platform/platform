"""Kümeleme eşiği taraması (etiketli 50 talep). Çalıştırma: python eval/calibrate.py"""

import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
import main
import recurring


def load() -> tuple[list[recurring.Item], list]:
    with open(os.path.join(HERE, "cluster_tickets.jsonl"), encoding="utf-8") as f:
        rows = [json.loads(x) for x in f if x.strip()]
    return [recurring.Item(r["id"], r["title"], r["description"]) for r in rows], [r["cluster"] for r in rows]


def pair_scores(groups: list[list[int]], truth: list, min_size: int = 4) -> dict:
    """Talep çiftleri üzerinden kesinlik / duyarlılık: aynı kümeye konan iki talep gerçekten aynı sorun mu?"""
    pred = [None] * len(truth)
    for n, g in enumerate(x for x in groups if len(x) >= min_size):
        for i in g:
            pred[i] = n
    tp = fp = fn = 0
    for i in range(len(truth)):
        for j in range(i):
            same_p = pred[i] is not None and pred[i] == pred[j]
            same_t = truth[i] is not None and truth[i] == truth[j]
            tp += same_p and same_t
            fp += same_p and not same_t
            fn += same_t and not same_p
    noise = [i for i, t in enumerate(truth) if t is None]
    p, r = tp / (tp + fp) if tp + fp else 0.0, tp / (tp + fn) if tp + fn else 0.0
    return {
        "precision": p, "recall": r, "f1": 2 * p * r / (p + r) if p + r else 0.0, "labels": pred,
        "clusters": len({x for x in pred if x is not None}), "noise_ok": sum(pred[i] is None for i in noise), "noise": len(noise),
    }  # fmt: skip


if __name__ == "__main__":
    items, truth = load()
    kw = recurring.keyword_vectors([i.text for i in items])
    sem = main.embed([i.text for i in items])
    for name, vecs, grid in (("anlam", sem, range(54, 82, 2)), ("kelime", kw, range(10, 50, 4))):
        print(name)
        for t in grid:
            s = pair_scores(recurring.agglomerate(vecs, t / 100), truth)
            print(f"  {t / 100:.2f} kesinlik {s['precision']:.2f} duyarlılık {s['recall']:.2f} F1 {s['f1']:.2f} küme {s['clusters']} gürültü {s['noise_ok']}/{s['noise']}")
