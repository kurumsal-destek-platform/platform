import io

import pytest

import extract


def _docx() -> bytes:
    docx = pytest.importorskip("docx")
    d = docx.Document()
    d.add_heading("IT El Kitabı", 0)
    d.add_paragraph(
        "Bu el kitabı çalışanların sık karşılaştığı sorunlar için hazırlanmıştır."
    )
    d.add_heading("Toplantı odası rezervasyonu", 1)
    d.add_paragraph("Outlook'ta Yeni Toplantı'ya tıklayın.", style="List Number")
    d.add_paragraph("Oda Bul ile Kat3-Toplantı odasını seçin.", style="List Number")
    d.add_heading("Masraf formu", 1)
    d.add_paragraph(
        "Masraf formları ERP'deki Masraf modülünden doldurulur ve yöneticiye onaya gönderilir."
    )
    b = io.BytesIO()
    d.save(b)
    return b.getvalue()


def test_word_baslik_stillerine_gore_bolunur():
    r = extract.extract("IT_El_Kitabi.docx", _docx())
    titles = [s["title"] for s in r["sections"]]
    assert titles == ["IT El Kitabı", "Toplantı odası rezervasyonu", "Masraf formu"]
    assert "Kat3-Toplantı" in r["sections"][1]["body"]


def test_markdown_ve_tek_kelimelik_baslik():
    md = "# Uzaktan destek\n\nIT ekibinin bağlanabilmesi için AnyDesk gerekir, Yazılım Merkezi'nden kurulur.\n\n## Güvenlik\n\nTanımadığınız kişilere asla AnyDesk numaranızı vermeyin, IT sizi önceden arar.\n"
    titles = [s["title"] for s in extract.extract("destek.md", md.encode())["sections"]]
    assert titles == [
        "Uzaktan destek",
        "Uzaktan destek: Güvenlik",
    ]  # Türkçe İ/ı doğru, tek kelime anlamlı hale gelir


def test_html_buyuk_harf_turkce():
    h = "<h1>İŞLEMLER</h1><p>Şifrenizi portal üzerinden değiştirebilirsiniz, işlem birkaç dakika sürer.</p>"
    assert extract.extract("a.html", h.encode())["sections"][0]["title"] == "İşlemler"


def test_desteklenmeyen_ve_bozuk_dosyalar_anlasilir_hata_verir():
    with pytest.raises(ValueError, match="docx"):
        extract.extract("eski.doc", b"xx")
    with pytest.raises(ValueError, match="Desteklenmeyen"):
        extract.extract("resim.exe", b"xx")
    with pytest.raises(ValueError, match="okunabilir metin"):
        extract.extract("bos.txt", b"   ")


def test_endpoint_onizleme(rag):
    r = rag.post("/extract", files={"file": ("IT_El_Kitabi.docx", _docx())})
    assert r.status_code == 200 and len(r.json()["sections"]) == 3
    assert rag.post("/extract", files={"file": ("x.pdf", b"bozuk")}).status_code == 422


def test_bolum_yolu_ve_sirali_tablo():
    docx = pytest.importorskip("docx")
    d = docx.Document()
    d.add_heading("Ağ el kitabı", 1)
    d.add_paragraph("Bu bölüm ofis ağının genel kurallarını anlatır, dikkatle okuyun.")
    d.add_heading("Portlar ve hizmetler", 2)
    t = d.add_table(rows=1, cols=2)
    t.rows[0].cells[0].text, t.rows[0].cells[1].text = "VPN", "500 ve 4500 numaralı UDP portları"
    d.add_paragraph("Tablodan sonra gelen açıklama satırı burada yer alır.")
    b = io.BytesIO()
    d.save(b)
    s = extract.extract("ag.docx", b.getvalue())["sections"][1]
    assert s["section"] == "Ağ el kitabı > Portlar ve hizmetler"
    assert s["body"].index("VPN | 500") < s["body"].index("Tablodan sonra")


def test_pdf_sayfa_numarasi_ve_yinelenen_ust_bilgi(monkeypatch):
    import pypdf

    class Page:
        def __init__(self, t):
            self.t = t

        def extract_text(self):
            return self.t

    titles = ["Kablosuz ağ", "Yazıcı kurulumu", "Toplantı odası"]

    class Reader:
        is_encrypted = False

        def __init__(self, _):
            self.pages = [Page(f"Şirket içi belge\n{n}. {titles[n - 1]}\nBu sayfada {n} numaralı konu ayrıntılı biçimde anlatılır.\nSayfa {n} / 3") for n in (1, 2, 3)]

    monkeypatch.setattr(pypdf, "PdfReader", Reader)
    r = extract.extract("a.pdf", b"%PDF-1.7 ...")
    assert [s["page"] for s in r["sections"]] == [1, 2, 3]
    assert "Şirket içi belge" not in str(r["sections"]) and "Sayfa 2" not in str(r["sections"])


def test_turu_uydurma_ve_zararli_dosyalar(rag):
    import zipfile

    with pytest.raises(ValueError, match="geçerli bir PDF"):
        extract.extract("a.pdf", b"MZ\x90\x00 calistirilabilir")
    with pytest.raises(ValueError, match="bozuk"):
        extract.extract("a.docx", b"PK bozuk")
    with pytest.raises(ValueError, match="metin dosyası değil"):
        extract.extract("a.txt", b"\x00\x01\x02ikili")
    b = io.BytesIO()
    with zipfile.ZipFile(b, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("word/document.xml", b"0" * (extract.MAX_UNZIPPED + 1))
    with pytest.raises(ValueError, match="çok büyük"):
        extract.extract("bomba.docx", b.getvalue())
    r = rag.post("/extract", files={"file": ("x.pdf", b"%PDF-1.4 bozuk")})
    assert r.status_code == 422 and "Error" not in r.text and "Traceback" not in r.text


def test_windows_1254_metni_turkce_okunur():
    assert "ğüşiöç" in extract.extract("a.txt", ("Türkçe karakterli eski bir metin dosyası: ğüşiöç. " * 2).encode("cp1254"))["sections"][0]["body"]
