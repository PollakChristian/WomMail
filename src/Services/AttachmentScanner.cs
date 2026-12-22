using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace WomMail.Services;

public enum ScanVerdict { Clean, Malicious, Suspicious, Unknown, Unavailable, Error }

/// <summary>Ergebnis einer Prüfung (Microsoft Defender oder VirusTotal).</summary>
public record ScanResult(ScanVerdict Verdict, string Text, int Malicious = 0, int Suspicious = 0, int Total = 0, string? Link = null)
{
    public bool IsThreat => Verdict is ScanVerdict.Malicious or ScanVerdict.Suspicious;
}

/// <summary>Gemeinsame Hilfen für die Anhang-Prüfung.</summary>
public static class AttachmentSafety
{
    /// <summary>Dateitypen, die Programme/Makros ausführen können – werden nie direkt geöffnet.</summary>
    static readonly HashSet<string> Dangerous = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".pif", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh",
        ".hta", ".msi", ".msp", ".msix", ".appx", ".appinstaller", ".lnk", ".url", ".jar", ".dll", ".cpl", ".reg", ".inf",
        ".scf", ".iso", ".img", ".vhd", ".vhdx", ".docm", ".dotm", ".xlsm", ".xltm", ".xlam", ".pptm", ".potm", ".ppam",
        ".one", ".chm", ".application", ".gadget", ".settingcontent-ms",
        ".xll", ".wll", ".xla", ".ppa", ".msc", ".sct", ".wsc", ".rdp", ".msu", ".msixbundle", ".appxbundle", ".diagcab",
        ".jnlp", ".vsto", ".library-ms", ".search-ms", ".ps1xml", ".ade", ".adp", ".mde", ".accde"
    };

    public static bool IsDangerousType(string fileName) => Dangerous.Contains(Path.GetExtension(fileName));

    public static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static string TempRoot => Path.Combine(Storage.LocalDir, "Anhaenge");

    /// <summary>Legt die Datei in einem eigenen Temp-Ordner ab und markiert sie als „aus dem Internet“
    /// (Office öffnet sie dann in der geschützten Ansicht).</summary>
    public static string WriteTemp(byte[] data, string fileName)
    {
        var dir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllBytes(path, data);
        MarkFromInternet(path);
        return path;
    }

    public static void MarkFromInternet(string path)
    {
        try { File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n"); } catch { }
    }

    /// <summary>Alte geöffnete Anhänge aufräumen (älter als 2 Tage).</summary>
    public static void CleanupTemp()
    {
        try
        {
            if (!Directory.Exists(TempRoot)) return;
            foreach (var d in Directory.GetDirectories(TempRoot))
                if (Directory.GetCreationTime(d) < DateTime.Now.AddDays(-2))
                    try { Directory.Delete(d, true); } catch { }
        }
        catch { }
    }

    /// <summary>Windows meldet beim Schreiben „Datei enthält einen Virus“ (Defender-Echtzeitschutz).</summary>
    public static bool IsVirusBlocked(Exception ex) =>
        ex is IOException io && (io.HResult == unchecked((int)0x800700E1) || io.HResult == unchecked((int)0x800700E2));
}

/// <summary>Prüfung auf diesem PC mit Microsoft Defender – es verlässt nichts den Computer.</summary>
public static class DefenderScan
{
    static string? Exe
    {
        get
        {
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", "MpCmdRun.exe");
            return File.Exists(p) ? p : null;
        }
    }

    public static async Task<ScanResult> ScanAsync(string file)
    {
        var exe = Exe;
        if (exe == null) return new(ScanVerdict.Unavailable, "Microsoft Defender ist auf diesem PC nicht vorhanden.");
        try
        {
            var psi = new ProcessStartInfo(exe, $"-Scan -ScanType 3 -File \"{file}\" -DisableRemediation")
            {
                CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try { await p.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { try { p.Kill(); } catch { } return new(ScanVerdict.Error, "Die Prüfung hat zu lange gedauert."); }
            await output;

            if (!File.Exists(file))
                return new(ScanVerdict.Malicious, "Schadsoftware erkannt – Defender hat die Datei entfernt.");
            return p.ExitCode switch
            {
                0 => new(ScanVerdict.Clean, "Keine Bedrohung gefunden."),
                2 => new(ScanVerdict.Malicious, "Schadsoftware erkannt!"),
                _ => new(ScanVerdict.Unavailable, "Defender ist nicht aktiv (vermutlich ist ein anderes Virenschutzprogramm installiert).")
            };
        }
        catch (Exception ex)
        {
            return new(ScanVerdict.Error, "Prüfung nicht möglich: " + ex.Message);
        }
    }
}

/// <summary>
/// Abfrage bei VirusTotal (API v3). Standardmäßig wird nur der SHA-256-Fingerabdruck gesendet –
/// der Inhalt der Datei verlässt den PC nur, wenn der Nutzer das Hochladen ausdrücklich bestätigt.
/// </summary>
public static class VirusTotal
{
    static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://www.virustotal.com/api/v3/"),
        Timeout = TimeSpan.FromMinutes(5)
    };

    static readonly Dictionary<string, ScanResult> Cache = new();

    public const string SignupUrl = "https://www.virustotal.com/gui/join-us";
    public const string EicarSha256 = "275a021bbfb6489e54d471899f7db9d1663fc695ec2fe2a2c4538aabf651fd0f";

    static string Key => Secret.Unprotect(Storage.Settings.VirusTotalKey);
    public static bool Configured => !string.IsNullOrWhiteSpace(Storage.Settings.VirusTotalKey);

    public static string ReportUrl(string sha256) => "https://www.virustotal.com/gui/file/" + sha256;

    static HttpRequestMessage Request(HttpMethod method, string url, string? key = null)
    {
        var r = new HttpRequestMessage(method, url);
        r.Headers.Add("x-apikey", key ?? Key);
        r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return r;
    }

    static ScanResult? HttpProblem(HttpStatusCode code) => code switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            new(ScanVerdict.Error, "Der VirusTotal-API-Schlüssel ist ungültig – bitte in den Einstellungen prüfen."),
        HttpStatusCode.TooManyRequests =>
            new(ScanVerdict.Error, "Abfragelimit von VirusTotal erreicht (4 pro Minute / 500 pro Tag). Bitte kurz warten."),
        _ => null
    };

    static ScanResult FromStats(JsonElement stats, string sha256)
    {
        int Get(string n) => stats.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        var mal = Get("malicious");
        var sus = Get("suspicious");
        var total = mal + sus + Get("undetected") + Get("harmless");
        var link = ReportUrl(sha256);
        if (mal > 0) return new(ScanVerdict.Malicious, $"{mal} von {total} Virenscannern melden Schadsoftware!", mal, sus, total, link);
        if (sus > 0) return new(ScanVerdict.Suspicious, $"{sus} von {total} Virenscannern halten die Datei für verdächtig.", mal, sus, total, link);
        return new(ScanVerdict.Clean, $"Unauffällig – keiner von {total} Virenscannern schlägt an.", 0, 0, total, link);
    }

    /// <summary>Fragt nur den Fingerabdruck ab (kein Datei-Inhalt).</summary>
    public static async Task<ScanResult> LookupAsync(string sha256, string? key = null)
    {
        if (key == null && !Configured)
            return new(ScanVerdict.Unavailable, "Nicht eingerichtet – API-Schlüssel unter „Konten & Einstellungen“ eintragen.");
        if (key == null && Cache.TryGetValue(sha256, out var cached)) return cached;
        try
        {
            using var resp = await Http.SendAsync(Request(HttpMethod.Get, "files/" + sha256, key));
            if (resp.StatusCode == HttpStatusCode.NotFound)
                return new(ScanVerdict.Unknown, "Diese Datei ist VirusTotal noch nicht bekannt.");
            if (HttpProblem(resp.StatusCode) is { } problem) return problem;
            resp.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var stats = doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("last_analysis_stats");
            var result = FromStats(stats, sha256);
            if (key == null) Cache[sha256] = result;
            return result;
        }
        catch (HttpRequestException) { return new(ScanVerdict.Error, "VirusTotal ist nicht erreichbar – keine Internetverbindung?"); }
        catch (TaskCanceledException) { return new(ScanVerdict.Error, "VirusTotal antwortet nicht."); }
        catch (Exception ex) { return new(ScanVerdict.Error, "VirusTotal-Prüfung fehlgeschlagen: " + ex.Message); }
    }

    /// <summary>Lädt die Datei hoch und wartet auf das Ergebnis (nur nach Zustimmung des Nutzers!).</summary>
    public static async Task<ScanResult> UploadAsync(byte[] data, string fileName, string sha256, IProgress<string> progress)
    {
        try
        {
            progress.Report("Datei wird zu VirusTotal hochgeladen …");
            var url = "files";
            if (data.Length > 32 * 1024 * 1024)
            {
                using var u = await Http.SendAsync(Request(HttpMethod.Get, "files/upload_url"));
                if (HttpProblem(u.StatusCode) is { } p1) return p1;
                u.EnsureSuccessStatusCode();
                using var ud = JsonDocument.Parse(await u.Content.ReadAsStringAsync());
                url = ud.RootElement.GetProperty("data").GetString()!;
            }

            var req = Request(HttpMethod.Post, url);
            var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(data);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "file", fileName);
            req.Content = form;

            string analysisId;
            using (var resp = await Http.SendAsync(req))
            {
                if (HttpProblem(resp.StatusCode) is { } p2) return p2;
                resp.EnsureSuccessStatusCode();
                using var d = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                analysisId = d.RootElement.GetProperty("data").GetProperty("id").GetString()!;
            }

            // Auf das Ergebnis warten – alle 15 s fragen (kostenloses Limit: 4 Abfragen pro Minute)
            var start = DateTime.Now;
            while (DateTime.Now - start < TimeSpan.FromMinutes(6))
            {
                var waited = (int)(DateTime.Now - start).TotalSeconds;
                progress.Report($"VirusTotal prüft die Datei mit rund 70 Virenscannern … ({waited} s)");
                await Task.Delay(TimeSpan.FromSeconds(15));
                using var a = await Http.SendAsync(Request(HttpMethod.Get, "analyses/" + analysisId));
                if (a.StatusCode == HttpStatusCode.TooManyRequests) continue;
                if (HttpProblem(a.StatusCode) is { } p3) return p3;
                a.EnsureSuccessStatusCode();
                using var ad = JsonDocument.Parse(await a.Content.ReadAsStringAsync());
                var attr = ad.RootElement.GetProperty("data").GetProperty("attributes");
                if (attr.GetProperty("status").GetString() == "completed")
                {
                    var result = FromStats(attr.GetProperty("stats"), sha256);
                    Cache[sha256] = result;
                    return result;
                }
            }
            return new(ScanVerdict.Error, "VirusTotal braucht ungewöhnlich lange. Das Ergebnis erscheint später im Bericht.", Link: ReportUrl(sha256));
        }
        catch (HttpRequestException) { return new(ScanVerdict.Error, "VirusTotal ist nicht erreichbar – keine Internetverbindung?"); }
        catch (TaskCanceledException) { return new(ScanVerdict.Error, "Das Hochladen hat zu lange gedauert."); }
        catch (Exception ex) { return new(ScanVerdict.Error, "Hochladen fehlgeschlagen: " + ex.Message); }
    }
}
