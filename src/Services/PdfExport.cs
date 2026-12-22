using System.Net;
using MimeKit;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using WomMail.Models;
using WomMail.UI;

namespace WomMail.Services;

/// <summary>
/// Hilfsfunktionen zum Speichern einer E-Mail als PDF.
/// Die PDF selbst erzeugt die WebView2-Ansicht (Druckfunktion von Edge), hier werden
/// Kopfbereich, eingebettete Anhänge und separat abgelegte Anhänge erledigt.
/// </summary>
public static class PdfExport
{
    public static string DefaultFileName(MimeMessage m) =>
        FileNames.Safe($"{m.Date.LocalDateTime:yyyy-MM-dd} {m.Subject}") + ".pdf";

    public static string AttachmentFolderFor(string pdfPath) =>
        Path.Combine(Path.GetDirectoryName(pdfPath)!, Path.GetFileNameWithoutExtension(pdfPath) + " – Anhänge");

    static string Enc(string? s) => WebUtility.HtmlEncode(s ?? "");

    static string Addresses(InternetAddressList l) =>
        string.Join(", ", l.Mailboxes.Select(x => string.IsNullOrWhiteSpace(x.Name) ? x.Address : $"{x.Name} <{x.Address}>"));

    /// <summary>Kopfbereich (Betreff, Absender, Empfänger, Datum, Anhänge) über dem E-Mail-Text.</summary>
    public static string Header(MimeMessage m, IReadOnlyList<AttachmentEntry> atts, PdfAttachmentMode mode, string? folderName)
    {
        var rows = new List<(string, string)>
        {
            ("Von", Enc(Addresses(m.From))),
            ("An", Enc(Addresses(m.To))),
        };
        if (m.Cc.Count > 0) rows.Add(("Cc", Enc(Addresses(m.Cc))));
        rows.Add(("Datum", Enc(m.Date.LocalDateTime.ToString("dddd, dd. MMMM yyyy, HH:mm 'Uhr'"))));

        if (atts.Count > 0)
        {
            var list = string.Join("<br>", atts.Select(a => "&#128206; " + Enc(a.Label)));
            var note = mode switch
            {
                PdfAttachmentMode.Embed => "In dieser PDF enthalten – im PDF-Programm über die Büroklammer bzw. „Anlagen“ öffnen.",
                PdfAttachmentMode.Separate => $"Separat gespeichert im Ordner „{Enc(folderName)}“.",
                _ => "Nicht mitgespeichert."
            };
            rows.Add(("Anhänge", list + $"<div class=\"note\">{note}</div>"));
        }

        var subject = string.IsNullOrWhiteSpace(m.Subject) ? "(kein Betreff)" : m.Subject;
        return
            "<style>" +
                        "body{padding:0 !important}" +
            ".wm-head{border-bottom:2px solid #1FB5C9;padding:0 0 10px;margin:0 0 18px;font-family:'Segoe UI',sans-serif}" +
            ".wm-head h1{font-size:19px;color:#0E2546;margin:0 0 10px;line-height:1.3}" +
            ".wm-head table{border-collapse:collapse;font-size:12px;color:#0B1B2E}" +
            ".wm-head th{text-align:left;vertical-align:top;color:#5B6B7D;font-weight:600;padding:2px 14px 2px 0;white-space:nowrap}" +
            ".wm-head td{padding:2px 0}" +
            ".wm-head .note{color:#5B6B7D;font-size:11px;margin-top:3px}" +
            "</style>" +
            $"<div class=\"wm-head\"><h1>{Enc(subject)}</h1><table>" +
            string.Concat(rows.Select(r => $"<tr><th>{r.Item1}</th><td>{r.Item2}</td></tr>")) +
            "</table></div>";
    }

    /// <summary>Bettet die Anhänge in die PDF ein (Ergebnis wird nach <paramref name="target"/> geschrieben).</summary>
    public static void Embed(string source, string target, IReadOnlyList<AttachmentEntry> atts, string? title)
    {
        var streams = new List<MemoryStream>();
        try
        {
            using var doc = PdfReader.Open(source, PdfDocumentOpenMode.Modify);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in atts)
            {
                var name = FileNames.Unique(a.Name, used.Contains);
                used.Add(name);
                var ms = new MemoryStream();
                a.WriteTo(ms);
                ms.Position = 0;
                streams.Add(ms);
                doc.AddEmbeddedFile(name, ms);
            }
            if (atts.Count > 0) doc.PageMode = PdfPageMode.UseAttachments;
            if (!string.IsNullOrWhiteSpace(title)) doc.Info.Title = title;
            doc.Info.Creator = "WomMail";
            doc.Save(target);
        }
        finally
        {
            foreach (var s in streams) s.Dispose();
        }
    }

    /// <summary>Speichert die Anhänge in einen Ordner. Gibt den Ordner zurück.</summary>
    public static string SaveSeparately(string folder, IReadOnlyList<AttachmentEntry> atts)
    {
        Directory.CreateDirectory(folder);
        foreach (var a in atts)
        {
            var name = FileNames.Unique(a.Name, n => File.Exists(Path.Combine(folder, n)));
            a.SaveTo(Path.Combine(folder, name));
            AttachmentSafety.MarkFromInternet(Path.Combine(folder, name));
        }
        return folder;
    }
}
