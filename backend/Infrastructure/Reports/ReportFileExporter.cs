using System.Globalization;
using System.Text;
using MiniExcelLibs;

namespace InfrastructureControlCenter.Infrastructure.Reports;

public static class ReportFileExporter
{
    public static byte[] ExportCsv(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyDictionary<string, string>> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", columns.Select(EscapeCsv)));
        foreach (var row in rows)
        {
            sb.AppendLine(string.Join(",", columns.Select(c => EscapeCsv(row.TryGetValue(c, out var v) ? v : ""))));
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static byte[] ExportExcel(string sheetName, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyDictionary<string, string>> rows)
    {
        using var ms = new MemoryStream();
        var dicts = rows.Select(r =>
        {
            var d = new Dictionary<string, object>();
            foreach (var col in columns)
                d[col] = r.TryGetValue(col, out var val) ? val : "";
            return d;
        }).ToList();

        if (dicts.Count == 0)
        {
            var emptyHeader = new Dictionary<string, object>();
            foreach (var col in columns) emptyHeader[col] = "";
            dicts.Add(emptyHeader);
        }

        ms.SaveAs(dicts, sheetName: sheetName);
        return ms.ToArray();
    }

    /// <summary>
    /// Generador PDF 1.4 autónomo (fuentes estándar Type1 Helvetica) sin dependencias gráficas de sistema operativo.
    /// </summary>
    public static byte[] ExportPdf(string title, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyDictionary<string, string>> rows)
    {
        var lines = new List<string>
        {
            $"INFRASTRUCTURE CONTROL CENTER - {title.ToUpperInvariant()}",
            $"Generado UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC | Total registros: {rows.Count}",
            new string('-', 92),
            string.Join(" | ", columns.Select(c => Truncate(c, 18)))
        };

        foreach (var row in rows.Take(400))
        {
            lines.Add(string.Join(" | ", columns.Select(c => Truncate(row.TryGetValue(c, out var v) ? v : "", 18))));
        }

        const int linesPerPage = 46;
        var pages = new List<List<string>>();
        for (var i = 0; i < lines.Count; i += linesPerPage)
            pages.Add(lines.Skip(i).Take(linesPerPage).ToList());
        if (pages.Count == 0) pages.Add(["Sin registros"]);

        // Build PDF objects: 1=Catalog, 2=Pages, 3=Font, then pairs of (Page, ContentStream)
        var objects = new List<string>
        {
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            "" // placeholder for Pages object 2
        };

        objects.Add("3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>\nendobj\n");

        var pageObjIds = new List<int>();
        foreach (var pageLines in pages)
        {
            var pageId = objects.Count + 1;
            var contentId = objects.Count + 2;
            pageObjIds.Add(pageId);

            var streamSb = new StringBuilder();
            streamSb.AppendLine("BT");
            streamSb.AppendLine("/F1 8 Tf");
            var y = 760;
            foreach (var line in pageLines)
            {
                streamSb.AppendLine(string.Format(CultureInfo.InvariantCulture, "1 0 0 1 32 {0} Tm ({1}) Tj", y, EscapePdfText(line)));
                y -= 15;
            }
            streamSb.AppendLine("ET");
            var contentStr = streamSb.ToString();

            objects.Add($"{pageId} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R >> >> /Contents {contentId} 0 R >>\nendobj\n");
            objects.Add($"{contentId} 0 obj\n<< /Length {Encoding.ASCII.GetByteCount(contentStr)} >>\nstream\n{contentStr}endstream\nendobj\n");
        }

        objects[1] = $"2 0 obj\n<< /Type /Pages /Kids [{string.Join(" ", pageObjIds.Select(id => $"{id} 0 R"))}] /Count {pageObjIds.Count} >>\nendobj\n";

        var pdf = new StringBuilder();
        pdf.Append("%PDF-1.4\n");
        var offsets = new List<int> { 0 };

        foreach (var obj in objects)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append(obj);
        }

        var xrefStart = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {offsets.Count}\n");
        pdf.Append("0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++)
            pdf.Append($"{offsets[i]:D10} 00000 n \n");

        pdf.Append($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefStart}\n%%EOF");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static string EscapeCsv(string val)
    {
        if (val.Contains('"') || val.Contains(',') || val.Contains('\n') || val.Contains('\r'))
            return $"\"{val.Replace("\"", "\"\"")}\"";
        return val;
    }

    private static string EscapePdfText(string input)
    {
        var ascii = new string(input.Select(ch => ch >= 32 && ch <= 126 ? ch : '?').ToArray());
        return ascii.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
    }

    private static string Truncate(string val, int maxLen)
        => val.Length <= maxLen ? val : val[..(maxLen - 1)] + ".";
}
