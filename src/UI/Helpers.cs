using System.Collections;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using MimeKit;
using WomMail.Models;

namespace WomMail.UI;

/// <summary>Wählt das Aussehen der Einträge in der Seitenleiste.</summary>
public class NavTemplateSelector : DataTemplateSelector
{
    public DataTemplate? HeaderTemplate { get; set; }
    public DataTemplate? AccountTemplate { get; set; }
    public DataTemplate? EntryTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container) =>
        (item as NavItem)?.Kind switch
        {
            NavKind.Header => HeaderTemplate,
            NavKind.Account => AccountTemplate,
            _ => EntryTemplate
        };
}

/// <summary>Sortierung: überfällig/fällig zuerst, dann wichtig, dann neueste.</summary>
public class TaskComparer : IComparer
{
    public int Compare(object? x, object? y)
    {
        if (x is not TaskItem a || y is not TaskItem b) return 0;
        if (a.Done && b.Done) return Nullable.Compare(b.DoneAt, a.DoneAt);
        var c = a.Done.CompareTo(b.Done);
        if (c != 0) return c;
        c = (a.Due ?? DateTime.MaxValue).CompareTo(b.Due ?? DateTime.MaxValue);
        if (c != 0) return c;
        c = b.Important.CompareTo(a.Important);
        if (c != 0) return c;
        return b.Created.CompareTo(a.Created);
    }
}

/// <summary>Anhang zum Anzeigen oder Versenden.</summary>
public class AttachmentEntry
{
    public string Name { get; init; } = "Anhang";
    public string? Path { get; init; }
    public MimeEntity? Entity { get; init; }
    public long Size { get; init; }
    public string Label => Size > 0 ? $"{Name}  ({FormatSize(Size)})" : Name;

    public static string FormatSize(long b) => b switch
    {
        < 1024 => $"{b} B",
        < 1024 * 1024 => $"{b / 1024.0:0} KB",
        _ => $"{b / 1024.0 / 1024.0:0.0} MB"
    };

    public static AttachmentEntry FromEntity(MimeEntity e)
    {
        string name;
        long size = 0;
        if (e is MimePart p)
        {
            name = p.FileName ?? "Anhang";
            try
            {
                var len = p.Content?.Stream?.Length ?? 0;
                size = p.ContentTransferEncoding == ContentEncoding.Base64 ? len * 3 / 4 : len;
            }
            catch { }
        }
        else if (e is MessagePart mp)
            name = (string.IsNullOrWhiteSpace(mp.Message?.Subject) ? "Nachricht" : mp.Message!.Subject) + ".eml";
        else
            name = e.ContentDisposition?.FileName ?? "Anhang";

        foreach (var ch in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
        // Windows ignoriert Punkte und Leerzeichen am Ende – sonst würde die Dateiendung nicht erkannt
        name = name.Trim().TrimEnd('.', ' ');
        if (name.Length == 0) name = "Anhang";
        return new AttachmentEntry { Name = name, Entity = e, Size = size };
    }

    public void SaveTo(string file)
    {
        using var fs = File.Create(file);
        WriteTo(fs);
    }

    public void WriteTo(Stream target)
    {
        if (Entity is MimePart p) p.Content?.DecodeTo(target);
        else if (Entity is MessagePart mp) mp.Message?.WriteTo(target);
        else if (Path != null) { using var src = File.OpenRead(Path); src.CopyTo(target); }
    }
}

public static class FileNames
{
    /// <summary>Macht aus beliebigem Text einen gültigen, nicht zu langen Dateinamen.</summary>
    public static string Safe(string? text, int max = 80)
    {
        var s = string.IsNullOrWhiteSpace(text) ? "E-Mail" : text.Trim();
        foreach (var ch in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(ch, '_');
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim(' ', '.');
        if (s.Length > max) s = s[..max].TrimEnd(' ', '.');
        return s.Length == 0 ? "E-Mail" : s;
    }

    /// <summary>Hängt " (2)", " (3)" … an, falls der Name schon vergeben ist.</summary>
    public static string Unique(string name, Func<string, bool> taken)
    {
        if (!taken(name)) return name;
        var stem = System.IO.Path.GetFileNameWithoutExtension(name);
        var ext = System.IO.Path.GetExtension(name);
        for (var i = 2; ; i++)
        {
            var candidate = $"{stem} ({i}){ext}";
            if (!taken(candidate)) return candidate;
        }
    }
}

public static class Shell
{
    /// <summary>Öffnet eine von WomMail selbst erzeugte Datei (z. B. die gespeicherte PDF).</summary>
    public static void OpenFile(string file)
    {
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); } catch { }
    }

    /// <summary>Öffnet nur Web-Links im Standardbrowser.</summary>
    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return;
        try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { }
    }

    public static void OpenFolder(string dir)
    {
        try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true }); } catch { }
    }
}

public static class TextUtil
{
    // NonBacktracking: Laufzeit wächst nur linear – sonst könnte eine präparierte E-Mail das Programm einfrieren
    const System.Text.RegularExpressions.RegexOptions Opt = System.Text.RegularExpressions.RegexOptions.IgnoreCase |
        System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.NonBacktracking;
    static readonly System.Text.RegularExpressions.Regex Drop = new(
        @"<script[^>]*>.*?</script\s*>|<style[^>]*>.*?</style\s*>|<head[^>]*>.*?</head\s*>", Opt);
    static readonly System.Text.RegularExpressions.Regex Breaks = new(@"<\s*(br|/p|/div|/tr|/h\d|/li|/blockquote)\b[^>]*>", Opt);
    static readonly System.Text.RegularExpressions.Regex Bullets = new(@"<\s*li\b[^>]*>", Opt);
    static readonly System.Text.RegularExpressions.Regex Tags = new(@"<[^>]+>", Opt);
    static readonly System.Text.RegularExpressions.Regex Blank = new(@"\n[ \t]*\n([ \t]*\n)+", Opt);

    /// <summary>Einfache Umwandlung von HTML in lesbaren Text (für Antworten und Aufgaben).</summary>
    public static string HtmlToText(string html)
    {
        var s = Drop.Replace(html, "");
        s = s.Replace("\r", "").Replace("\n", " ");
        s = Breaks.Replace(s, "\n");
        s = Bullets.Replace(s, "• ");
        s = Tags.Replace(s, "");
        s = System.Net.WebUtility.HtmlDecode(s).Replace(' ', ' ');
        s = string.Join("\n", s.Split('\n').Select(l => l.Trim()));
        return Blank.Replace(s, "\n\n").Trim();
    }
}
