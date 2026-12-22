"""OpenAPI tanımını tarama için hazırlar: oturumu bozacak uçları çıkarır, sunucu adresini ayarlar.

    python3 security/zap/kapsam.py <swagger.json> <çıktı.json> <hedef-adres>

Aktif tarama her uca saldırı isteği gönderir. Çıkış yapma, şifre değiştirme, iki adımlı doğrulama, kullanıcıyı
devre dışı bırakma gibi uçlar taramanın kendi oturumunu düşürür ve geri kalan taramayı anlamsız kılar;
bunlar ayrıca birim testleri ve smoke testiyle denetlenir.
"""

import json
import re
import sys

HARIC = [
    r"^/api/auth/(logout|logout-all|change-password|set-password|mfa|sessions|register|sso)",
    r"^/api/users/\{[^}]+\}/(active|role|mfa)",
    r"^/api/privacy/(users/\{[^}]+\}/anonymize|tenant)",
    r"^/api/admin/sso",
    r"^/api/auth/me/appearance",
]


def main(src: str, dst: str, hedef: str) -> None:
    with open(src, encoding="utf-8") as f:
        spec = json.load(f)
    once = len(spec.get("paths", {}))
    spec["paths"] = {
        p: v
        for p, v in spec.get("paths", {}).items()
        if not any(re.search(h, p) for h in HARIC)
    }
    spec["servers"] = [{"url": hedef}]
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(spec, f)
    print(
        f"Taranacak uç: {len(spec['paths'])} / {once} (oturumu bozan {once - len(spec['paths'])} uç hariç)"
    )


if __name__ == "__main__":
    main(*sys.argv[1:4])
