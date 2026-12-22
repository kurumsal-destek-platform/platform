using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Platform.Api;

// Excel (.xlsx) üretici. Office Open XML (ECMA-376) biçiminin en küçük geçerli hâli: tek sayfa, kalın ve sabit başlık,
// otomatik filtre, tarih/sayı/yüzde biçimleri, sütun genişlikleri. Paket gerektirmez.
// Metinler "inline string" yazılır: Excel bunları formül olarak çalıştırmaz (=, +, @ ile başlayan değerler güvenli).
public static class Xlsx
{
    public enum Kind { Text, Number, Integer, Percent, DateTime, Date }
    public record Column(string Label, Kind Type = Kind.Text, double? Width = null);

    // Stil sırası styles.xml'deki cellXfs ile aynı
    private const int StyleText = 0, StyleHeader = 1, StyleDateTime = 2, StyleDate = 3, StyleNumber = 4, StyleInteger = 5, StylePercent = 6, StyleTitle = 7;

    public static byte[] Build(string sheetName, string? title, IReadOnlyList<Column> cols, IEnumerable<object?[]> rows)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Put(zip, "[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>
                """);
            Put(zip, "_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>
                """);
            Put(zip, "xl/_rels/workbook.xml.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>
                """);
            var name = SheetName(sheetName);
            var headerRow = title is null ? 1 : 3;
            var last = $"{Col(cols.Count - 1)}{headerRow}";
            Put(zip, "xl/workbook.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{Esc(name)}" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm._FilterDatabase" localSheetId="0" hidden="1">'{name.Replace("'", "''")}'!$A${headerRow}:${Col(cols.Count - 1)}${headerRow}</definedName></definedNames></workbook>
                """);
            Put(zip, "xl/styles.xml", Styles);
            Put(zip, "xl/worksheets/sheet1.xml", Sheet(title, cols, rows, headerRow));
        }
        return ms.ToArray();
    }

    private const string Styles = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="3"><numFmt numFmtId="164" formatCode="dd.mm.yyyy hh:mm"/><numFmt numFmtId="165" formatCode="dd.mm.yyyy"/><numFmt numFmtId="166" formatCode="#,##0.0"/></numFmts><fonts count="3"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/><family val="2"/></font><font><b/><sz val="14"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF1D6B63"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="8"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="1" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="10" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>
        """;

    private static string Sheet(string? title, IReadOnlyList<Column> cols, IEnumerable<object?[]> rows, int headerRow)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");
        sb.Append($"""<sheetViews><sheetView workbookViewId="0"><pane ySplit="{headerRow}" topLeftCell="A{headerRow + 1}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        sb.Append("<cols>");
        for (var i = 0; i < cols.Count; i++)
        {
            var w = cols[i].Width ?? cols[i].Type switch { Kind.DateTime => 17, Kind.Date => 12, Kind.Text => Math.Clamp(cols[i].Label.Length + 6, 12, 50), _ => Math.Max(cols[i].Label.Length + 4, 10) };
            sb.Append(CultureInfo.InvariantCulture, $"""<col min="{i + 1}" max="{i + 1}" width="{w}" customWidth="1"/>""");
        }
        sb.Append("</cols><sheetData>");
        if (title is not null)
            sb.Append($"""<row r="1"><c r="A1" t="inlineStr" s="{StyleTitle}"><is><t>{Esc(title)}</t></is></c></row>""");
        sb.Append($"""<row r="{headerRow}">""");
        for (var i = 0; i < cols.Count; i++)
            sb.Append($"""<c r="{Col(i)}{headerRow}" t="inlineStr" s="{StyleHeader}"><is><t>{Esc(cols[i].Label)}</t></is></c>""");
        sb.Append("</row>");
        var r = headerRow;
        foreach (var row in rows)
        {
            r++;
            sb.Append($"""<row r="{r}">""");
            for (var i = 0; i < cols.Count && i < row.Length; i++)
            {
                var v = row[i];
                if (v is null) continue;
                var cell = $"{Col(i)}{r}";
                switch (cols[i].Type)
                {
                    case Kind.DateTime or Kind.Date when v is DateTime d:
                        sb.Append(CultureInfo.InvariantCulture, $"""<c r="{cell}" s="{(cols[i].Type == Kind.Date ? StyleDate : StyleDateTime)}"><v>{d.ToOADate()}</v></c>""");
                        break;
                    case Kind.Number or Kind.Integer or Kind.Percent when Num(v) is double n && double.IsFinite(n):
                        var s = cols[i].Type switch { Kind.Integer => StyleInteger, Kind.Percent => StylePercent, _ => StyleNumber };
                        sb.Append(CultureInfo.InvariantCulture, $"""<c r="{cell}" s="{s}"><v>{n}</v></c>""");
                        break;
                    case Kind.Number or Kind.Integer or Kind.Percent or Kind.DateTime or Kind.Date when v is double or float or int or long or decimal or DateTime:
                        break;   // sayı/tarih sütununda geçersiz değer (NaN, ∞) boş bırakılır
                    default:
                        sb.Append($"""<c r="{cell}" t="inlineStr"><is><t xml:space="preserve">{Esc(Convert.ToString(v, CultureInfo.GetCultureInfo("tr-TR")) ?? "")}</t></is></c>""");
                        break;
                }
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData>");
        sb.Append($"""<autoFilter ref="A{headerRow}:{Col(cols.Count - 1)}{Math.Max(r, headerRow)}"/>""");
        sb.Append("</worksheet>");
        return sb.ToString();
    }

    private static double? Num(object v) => v switch
    {
        int i => i, long l => l, double d => d, float f => f, decimal m => (double)m, _ => null,
    };

    // A, B, …, Z, AA, AB…
    public static string Col(int index)
    {
        var s = "";
        for (var n = index + 1; n > 0; n = (n - 1) / 26) s = (char)('A' + (n - 1) % 26) + s;
        return s;
    }

    // XML'de izin verilmeyen kontrol karakterleri atılır (talep metninde olabilir), sonra kaçırılır
    public static string Esc(string s)
    {
        var clean = new StringBuilder(s.Length);
        foreach (var ch in s)
            if (ch is '\t' or '\n' or '\r' || ch >= 0x20 && ch != 0xFFFE && ch != 0xFFFF) clean.Append(ch);
        var t = clean.ToString();
        return SecurityElement.Escape(t.Length > 32000 ? t[..32000] : t)!;   // Excel hücre sınırı 32.767
    }

    // Sayfa adı: en fazla 31 karakter, : \ / ? * [ ] olamaz
    public static string SheetName(string s)
    {
        var n = new string(s.Select(c => ":\\/?*[]".Contains(c) ? ' ' : c).ToArray()).Trim();
        return n.Length == 0 ? "Rapor" : n.Length > 31 ? n[..31] : n;
    }

    private static void Put(ZipArchive zip, string path, string content)
    {
        var e = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
        w.Write(content.Trim());
    }
}
