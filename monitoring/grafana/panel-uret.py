"""Grafana panosunu (dashboards/esenn.json) üretir. Panoyu değiştirmek için bu dosyayı düzenleyip çalıştırın:
python3 monitoring/grafana/panel-uret.py
"""

import json
import os

DS = {"type": "prometheus", "uid": "prometheus"}
panels = []
_id = 0


def pid():
    global _id
    _id += 1
    return _id


def t(expr, legend="", instant=False):
    return {
        "datasource": DS,
        "expr": expr,
        "legendFormat": legend,
        "refId": chr(64 + 1),
        "instant": instant,
        "range": not instant,
    }


def targets(*ts):
    out = []
    for i, x in enumerate(ts):
        x = dict(x)
        x["refId"] = chr(65 + i)
        out.append(x)
    return out


def row(title, y):
    panels.append(
        {
            "type": "row",
            "title": title,
            "id": pid(),
            "collapsed": False,
            "gridPos": {"h": 1, "w": 24, "x": 0, "y": y},
            "panels": [],
        }
    )


def stat(
    title,
    expr,
    x,
    y,
    w=3,
    unit="short",
    thresholds=None,
    decimals=None,
    desc="",
    mappings=None,
):
    panels.append(
        {
            "type": "stat",
            "title": title,
            "description": desc,
            "id": pid(),
            "datasource": DS,
            "gridPos": {"h": 4, "w": w, "x": x, "y": y},
            "targets": targets(t(expr, instant=True)),
            "options": {
                "reduceOptions": {"calcs": ["lastNotNull"]},
                "colorMode": "background",
                "graphMode": "none",
                "textMode": "value",
            },
            "fieldConfig": {
                "defaults": {
                    "unit": unit,
                    "decimals": decimals,
                    "mappings": mappings or [],
                    "thresholds": {
                        "mode": "absolute",
                        "steps": thresholds or [{"color": "#2a6fdb", "value": None}],
                    },
                },
                "overrides": [],
            },
        }
    )


def ts(title, tlist, x, y, w=12, h=8, unit="short", desc="", stack=False):
    panels.append(
        {
            "type": "timeseries",
            "title": title,
            "description": desc,
            "id": pid(),
            "datasource": DS,
            "gridPos": {"h": h, "w": w, "x": x, "y": y},
            "targets": targets(*tlist),
            "fieldConfig": {
                "defaults": {
                    "unit": unit,
                    "custom": {
                        "lineWidth": 2,
                        "fillOpacity": 12,
                        "showPoints": "never",
                        "stacking": {"mode": "normal" if stack else "none"},
                    },
                },
                "overrides": [],
            },
            "options": {
                "legend": {"displayMode": "list", "placement": "bottom"},
                "tooltip": {"mode": "multi"},
            },
        }
    )


def table(title, expr, x, y, w=12, h=8, unit="s", value="p95", desc=""):
    panels.append(
        {
            "type": "table",
            "title": title,
            "description": desc,
            "id": pid(),
            "datasource": DS,
            "gridPos": {"h": h, "w": w, "x": x, "y": y},
            "targets": targets({**t(expr, instant=True), "format": "table"}),
            "transformations": [
                {
                    "id": "organize",
                    "options": {
                        "excludeByName": {"Time": True},
                        "renameByName": {"route": "Uç", "Value": value},
                    },
                }
            ],
            "fieldConfig": {"defaults": {"unit": unit, "decimals": 3}, "overrides": []},
            "options": {"sortBy": [{"displayName": value, "desc": True}]},
        }
    )


def bargauge(title, expr, legend, x, y, w=12, h=8):
    panels.append(
        {
            "type": "bargauge",
            "title": title,
            "id": pid(),
            "datasource": DS,
            "gridPos": {"h": h, "w": w, "x": x, "y": y},
            "targets": targets(t(expr, legend, instant=True)),
            "options": {
                "orientation": "horizontal",
                "displayMode": "gradient",
                "reduceOptions": {"calcs": ["lastNotNull"]},
            },
            "fieldConfig": {
                "defaults": {
                    "thresholds": {
                        "mode": "absolute",
                        "steps": [{"color": "#2a6fdb", "value": None}],
                    }
                },
                "overrides": [],
            },
        }
    )


API = 'route!~"/hubs.*|/health.*"'
GREEN, YELLOW, RED = "#1b9e77", "#e6a700", "#d64545"

row("Genel durum", 0)
stat(
    "API",
    'up{job="esenn-api"}',
    0,
    1,
    mappings=[
        {
            "type": "value",
            "options": {
                "0": {"text": "KAPALI", "color": RED},
                "1": {"text": "AYAKTA", "color": GREEN},
            },
        }
    ],
    thresholds=[{"color": RED, "value": None}, {"color": GREEN, "value": 1}],
)
stat(
    "İstek / sn",
    f"sum(rate(esenn_http_requests_total{{{API}}}[1m]))",
    3,
    1,
    unit="reqps",
    decimals=1,
)
stat(
    "Hata oranı (5xx)",
    'sum(rate(esenn_http_requests_total{status="5xx"}[5m])) / clamp_min(sum(rate(esenn_http_requests_total[5m])), 0.0001) or vector(0)',
    6,
    1,
    unit="percentunit",
    decimals=2,
    thresholds=[
        {"color": GREEN, "value": None},
        {"color": YELLOW, "value": 0.01},
        {"color": RED, "value": 0.05},
    ],
)
stat(
    "p95 yanıt süresi",
    f"histogram_quantile(0.95, sum by (le) (rate(esenn_http_request_duration_seconds_bucket{{{API}}}[5m])))",
    9,
    1,
    unit="s",
    decimals=3,
    thresholds=[
        {"color": GREEN, "value": None},
        {"color": YELLOW, "value": 0.5},
        {"color": RED, "value": 1},
    ],
)
stat(
    "Açık talepler",
    'sum(esenn_tickets{status=~"open|assigned|in_progress|waiting|pending_approval"})',
    12,
    1,
)
stat(
    "SLA'sı aşılan",
    "esenn_tickets_sla_breached_open",
    15,
    1,
    thresholds=[{"color": GREEN, "value": None}, {"color": RED, "value": 1}],
    desc="Çözüm süresi geçmiş ve hâlâ açık talepler",
)
stat(
    "Onay bekleyen",
    "esenn_approvals_pending",
    18,
    1,
    thresholds=[{"color": GREEN, "value": None}, {"color": YELLOW, "value": 10}],
)
stat("Açık oturum", "esenn_sessions_active", 21, 1)

row("Trafik ve hız", 5)
ts(
    "İstekler (sonuca göre)",
    [
        t(
            f"sum by (status) (rate(esenn_http_requests_total{{{API}}}[1m]))",
            "{{status}}",
        )
    ],
    0,
    6,
    unit="reqps",
    stack=True,
)
ts(
    "Yanıt süresi",
    [
        t(
            f"histogram_quantile(0.50, sum by (le) (rate(esenn_http_request_duration_seconds_bucket{{{API}}}[5m])))",
            "medyan",
        ),
        t(
            f"histogram_quantile(0.95, sum by (le) (rate(esenn_http_request_duration_seconds_bucket{{{API}}}[5m])))",
            "p95",
        ),
        t(
            f"histogram_quantile(0.99, sum by (le) (rate(esenn_http_request_duration_seconds_bucket{{{API}}}[5m])))",
            "p99",
        ),
    ],
    12,
    6,
    unit="s",
)
table(
    "En yavaş uçlar (p95, son 15 dk)",
    f"topk(10, histogram_quantile(0.95, sum by (le, route) (rate(esenn_http_request_duration_seconds_bucket{{{API}}}[15m]))))",
    0,
    14,
)
table(
    "En çok çağrılan uçlar (istek/sn)",
    f"topk(10, sum by (route) (rate(esenn_http_requests_total{{{API}}}[15m])))",
    12,
    14,
    unit="reqps",
    value="istek/sn",
)

row("Yapay zekâ ve iç servisler", 22)
ts(
    "İç servis yanıt süresi (p95)",
    [
        t(
            "histogram_quantile(0.95, sum by (le, target) (rate(esenn_outbound_request_duration_seconds_bucket[5m])))",
            "{{target}}",
        )
    ],
    0,
    23,
    unit="s",
)
ts(
    "İç servis çağrıları",
    [
        t(
            "sum by (target, outcome) (rate(esenn_outbound_requests_total[5m]))",
            "{{target}} · {{outcome}}",
        )
    ],
    12,
    23,
    unit="reqps",
)

row("İş ölçümleri", 31)
bargauge("Talepler (duruma göre)", "esenn_tickets", "{{status}}", 0, 32)
ts(
    "Son bir saatte açılan talepler",
    [t("esenn_tickets_created_last_hour", "talep / saat")],
    12,
    32,
)
ts(
    "Güvenlik: reddedilen istekler",
    [
        t(
            '(sum(rate(esenn_http_requests_total{status="401"}[5m])) or vector(0)) * 60',
            "401 kimliksiz / dk",
        ),
        t(
            '(sum(rate(esenn_http_requests_total{status="403"}[5m])) or vector(0)) * 60',
            "403 yetkisiz / dk",
        ),
        t(
            '(sum(rate(esenn_http_requests_total{status="429"}[5m])) or vector(0)) * 60',
            "429 hız sınırı / dk",
        ),
    ],
    0,
    40,
    desc="Ani artış kaba kuvvet ya da yetkisiz erişim denemesine işaret edebilir",
)
panels.append(
    {
        "type": "alertlist",
        "title": "Uyarılar",
        "id": pid(),
        "gridPos": {"h": 8, "w": 12, "x": 12, "y": 40},
        "options": {
            "alertListOptions": {},
            "showOptions": "current",
            "maxItems": 10,
            "sortOrder": 1,
            "stateFilter": {"firing": True, "pending": True},
            "datasource": "Prometheus",
            "alertInstanceLabelFilter": "",
            "dashboardAlerts": False,
        },
    }
)

row("Sunucu", 48)
ts(
    "Bellek",
    [
        t("process_resident_memory_bytes", "fiziksel"),
        t("dotnet_gc_heap_bytes", "yönetilen (GC)"),
    ],
    0,
    49,
    w=8,
    unit="bytes",
)
ts(
    "Eşzamanlı istek ve iş parçacığı",
    [
        t("esenn_http_requests_in_flight", "işlenen istek"),
        t("dotnet_threadpool_threads", "iş parçacığı"),
        t("dotnet_threadpool_queue_length", "kuyruk"),
    ],
    8,
    49,
    w=8,
)
ts(
    "Veritabanı bağlantıları",
    [
        t('sum(pg_stat_database_numbackends{datname="platform"})', "bağlantı"),
        t('rate(pg_stat_database_xact_commit{datname="platform"}[5m])', "işlem / sn"),
    ],
    16,
    49,
    w=8,
)

dash = {
    "uid": "esenn",
    "title": "ESENN — canlı durum",
    "tags": ["esenn"],
    "timezone": "browser",
    "schemaVersion": 39,
    "version": 1,
    "refresh": "10s",
    "time": {"from": "now-30m", "to": "now"},
    "editable": False,
    "graphTooltip": 1,
    "panels": panels,
    "description": "API trafiği, yanıt süreleri, yapay zekâ servisleri, talep ve SLA durumu",
}
yol = os.path.join(os.path.dirname(__file__), "dashboards", "esenn.json")
with open(yol, "w", encoding="utf-8") as f:
    json.dump(dash, f, ensure_ascii=False, indent=1)
print(f"{yol}: {len(panels)} panel")
