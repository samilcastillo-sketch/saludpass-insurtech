using System.Globalization;
using System.Text;
using SaludPass.Application.DTOs;
using SaludPass.Application.Interfaces;

namespace SaludPass.Infrastructure.Pdf;

/// <summary>
/// Generador mínimo y sin dependencias externas de comprobantes PDF 1.4 válidos.
/// Garantiza tabla xref exacta y escape seguro para cadenas PDF (WinAnsi/ASCII).
/// </summary>
public class SimpleReceiptPdfGenerator : IReceiptPdfGenerator
{
    public byte[] GenerateReceiptPdf(PaymentReceiptDto r)
    {
        var contentBuilder = new StringBuilder();

        // Banda superior de encabezado (teal SaludPass)
        contentBuilder.AppendLine("0.04 0.36 0.42 rg");
        contentBuilder.AppendLine("36 740 523 64 re f");

        WriteText(contentBuilder, "/F2", 20, 52, 775, "SaludPass Insurtech", 1, 1, 1);
        WriteText(contentBuilder, "/F1", 10, 52, 756, "Comprobante Oficial de Pago de Prima", 0.85, 0.94, 0.95);
        WriteText(contentBuilder, "/F2", 12, 415, 768, r.ReceiptNumber, 1, 1, 1);

        // Cuerpo de detalles
        double y = 700;
        WriteText(contentBuilder, "/F2", 13, 52, y, "RESUMEN DEL PAGO", 0.04, 0.36, 0.42);
        y -= 10;
        contentBuilder.AppendLine("0.85 0.88 0.91 RG 1 w");
        contentBuilder.AppendLine($"52 {y:F1} m 543 {y:F1} l S");
        y -= 24;

        var rows = new (string Label, string Value)[]
        {
            ("Estado", r.Status),
            ("Poliza", r.PolicyNumber),
            ("Plan", r.PlanName),
            ("Titular", r.HolderName),
            ("Cedula", r.HolderMaskedDocumentId),
            ("Periodo facturado", $"{r.PeriodYear}-{r.PeriodMonth:D2}"),
            ("Monto pagado", $"{r.Currency} {r.AmountDop.ToString("N2", CultureInfo.InvariantCulture)}"),
            ("Metodo de pago", r.PaymentMethod),
            ("Instrumento", r.MaskedInstrument),
            ("Referencia pasarela", r.GatewayReference),
            ("Clave idempotencia", r.IdempotencyKey),
            ("Fecha (UTC)", r.PaidAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture))
        };

        foreach (var (label, value) in rows)
        {
            WriteText(contentBuilder, "/F2", 10, 52, y, label + ":", 0.30, 0.36, 0.41);
            WriteText(contentBuilder, "/F1", 10, 195, y, value, 0.08, 0.13, 0.17);
            y -= 22;
        }

        // Caja de total
        y -= 12;
        contentBuilder.AppendLine("0.93 0.97 0.96 rg");
        contentBuilder.AppendLine($"52 {y - 26:F1} 491 44 re f");
        WriteText(contentBuilder, "/F2", 12, 68, y - 8, "TOTAL COBRADO:", 0.04, 0.36, 0.42);
        WriteText(contentBuilder, "/F2", 16, 360, y - 9, $"{r.Currency} {r.AmountDop.ToString("N2", CultureInfo.InvariantCulture)}", 0.08, 0.42, 0.30);

        // Pie de página
        WriteText(contentBuilder, "/F1", 8, 52, 72, "Documento generado automaticamente por SaludPass API (Fase 4 - Demo de Portafolio).", 0.45, 0.50, 0.55);
        WriteText(contentBuilder, "/F1", 8, 52, 58, "Protegido contra cobros duplicados mediante Idempotency-Key y verificacion SHA-256.", 0.45, 0.50, 0.55);

        var streamBytes = Encoding.ASCII.GetBytes(contentBuilder.ToString());

        var objects = new List<byte[]>
        {
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R >> >> /Contents 6 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>"),
            BuildStreamObject(streamBytes)
        };

        using var ms = new MemoryStream();
        WriteAscii(ms, "%PDF-1.4\n");

        var offsets = new List<long> { 0 };
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(ms.Position);
            WriteAscii(ms, $"{i + 1} 0 obj\n");
            ms.Write(objects[i]);
            WriteAscii(ms, "\nendobj\n");
        }

        var xrefOffset = ms.Position;
        WriteAscii(ms, $"xref\n0 {objects.Count + 1}\n");
        WriteAscii(ms, "0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++)
        {
            WriteAscii(ms, $"{offsets[i]:D10} 00000 n \n");
        }

        WriteAscii(ms, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return ms.ToArray();
    }

    private static byte[] BuildStreamObject(byte[] streamBytes)
    {
        using var ms = new MemoryStream();
        WriteAscii(ms, $"<< /Length {streamBytes.Length} >>\nstream\n");
        ms.Write(streamBytes);
        WriteAscii(ms, "\nendstream");
        return ms.ToArray();
    }

    private static void WriteText(StringBuilder sb, string font, double size, double x, double y, string text, double r, double g, double b)
    {
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F2} {1:F2} {2:F2} rg", r, g, b));
        sb.AppendLine($"BT {font} {size.ToString(CultureInfo.InvariantCulture)} Tf {x.ToString(CultureInfo.InvariantCulture)} {y.ToString(CultureInfo.InvariantCulture)} Td ({EscapePdfAscii(text)}) Tj ET");
    }

    private static string EscapePdfAscii(string input)
    {
        // Normalizamos acentos básicos para fuente Type1 Helvetica ASCII sin dependencias.
        var normalized = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;
            if (ch < 32 || ch > 126)
                continue;
            if (ch is '\\' or '(' or ')')
                sb.Append('\\');
            sb.Append(ch);
        }
        return sb.ToString();
    }

    private static void WriteAscii(MemoryStream ms, string s)
    {
        var bytes = Encoding.ASCII.GetBytes(s);
        ms.Write(bytes, 0, bytes.Length);
    }
}
