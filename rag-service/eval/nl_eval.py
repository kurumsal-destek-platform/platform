"""Doğal dil filtresi ölçümü: her alan ayrı ayrı ve cümlenin tamamı (tüm alanlar doğru mu)."""

import json
import os
import sys
from datetime import datetime, timedelta

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
import nlquery as nl

FIELDS = ["created_from", "created_to", "status", "priority", "category", "department", "assignee", "reporter", "sla_breached", "unassigned", "group_by", "metric"]
EMPTY = {"status": [], "priority": [], "category": [], "department": [], "sla_breached": False, "unassigned": False, "metric": "count"}


def load() -> tuple[dict, list[dict]]:
    with open(os.path.join(HERE, "nl_context.json"), encoding="utf-8") as f:
        ctx = json.load(f)
    with open(os.path.join(HERE, "nl_queries.jsonl"), encoding="utf-8") as f:
        return ctx, [json.loads(x) for x in f if x.strip()]


def normalize(filt: dict, group_by, metric) -> dict:
    """Servisin cevabını beklenen biçime çevirir: tarihler Türkiye günü, listeler sıralı."""
    out = {**EMPTY, **filt, "group_by": group_by, "metric": metric or "count"}
    for k in ("created_from", "created_to"):
        if out.get(k):
            out[k] = (datetime.strptime(out[k], "%Y-%m-%dT%H:%M:%SZ") + timedelta(hours=3)).strftime("%Y-%m-%d")
    return {k: sorted(out[k]) if isinstance(out.get(k), list) else out.get(k) for k in FIELDS}


def score(items: list[dict], answers: list[dict | None]) -> dict:
    """answers: normalize edilmiş filtre; anlaşılmadı / engellendi ise None."""
    rows, per = [], {k: [0, 0] for k in FIELDS}
    for it, got in zip(items, answers):
        if it["expect"] is None:
            rows.append({"q": it["q"], "split": it["split"], "ok": got is None, "diff": {} if got is None else {"anlaşıldı": True}})
            continue
        want = {k: sorted(v) if isinstance(v, list) else v for k, v in {**dict.fromkeys(FIELDS), **EMPTY, **it["expect"]}.items()}
        diff = {}
        for k in FIELDS:
            ok = got is not None and got[k] == want[k]
            relevant = want[k] not in (None, [], False, "count") or (got is not None and got[k] not in (None, [], False, "count"))
            if relevant:
                per[k][1] += 1
                per[k][0] += ok
            if not ok:
                diff[k] = {"beklenen": want[k], "gelen": got[k] if got else None}
        rows.append({"q": it["q"], "split": it["split"], "ok": not diff, "diff": diff})
    return {"rows": rows, "fields": {k: v for k, v in per.items() if v[1]}}


def rules_only(ctx: dict, q: str) -> dict | None:
    now = datetime.fromisoformat(ctx["now"])
    p = nl.parse(q, now, ctx["categories"], ctx["departments"], [nl.Person(**x) for x in ctx["people"]])
    return normalize(p.filter(), p.group_by, p.metric) if p.understood else None


if __name__ == "__main__":
    ctx, items = load()
    show = sys.argv[1] if len(sys.argv) > 1 else "all"
    res = score(items, [rules_only(ctx, i["q"]) for i in items])
    for s in ("dev", "test"):
        r = [x for x in res["rows"] if x["split"] == s]
        print(s, sum(x["ok"] for x in r), "/", len(r))
        for x in r:
            if not x["ok"] and show in ("all", s):
                print("  ✗", x["q"], json.dumps(x["diff"], ensure_ascii=False))
