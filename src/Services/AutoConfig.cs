using System.Net.Http;
using System.Reflection;
using System.Xml.Linq;
using DnsClient;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Security;
using WomMail.Models;

namespace WomMail.Services;

public record ServerSettings(string Host, int Port, SecurityMode Security, string UserName);

/// <summary>Ergebnis der automatischen Erkennung.</summary>
public record AutoConfigResult(
    ServerSettings? Imap, ServerSettings? Smtp,
    string Provider, string Source,
    bool IsMicrosoft = false, bool OAuthOnly = false, string? Hint = null, bool SaveSent = true);

/// <summary>
/// Findet IMAP- und SMTP-Server zu einer E-Mail-Adresse – wie Thunderbird, in dieser Reihenfolge:
///  1. Anbieter-Datenbank in WomMail (Thunderbird-ISPDB, ~960 Domains, offline) + WomMails eigene Liste
///  2. Selbstauskunft des Anbieters (autoconfig.&lt;domain&gt; bzw. &lt;domain&gt;/.well-known/autoconfig)
///  3. Aktuelle Online-Fassung der ISPDB (autoconfig.thunderbird.net – erhält nur die Domain)
///  4. MX-Eintrag der Domain (z. B. eigene Domain bei Strato/IONOS/Google/Microsoft) → wieder 1 und 3
///  5. Ausprobieren üblicher Servernamen (imap./mail./smtp. …) mit echter Verbindung
/// </summary>
public static class AutoConfig
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    static Dictionary<string, XElement>? _index;
    static readonly object IndexLock = new();

    static readonly string[] MicrosoftMx = { "protection.outlook.com", "outlook.com", "hotmail.com" };

    public static string Domain(string email)
    {
        var i = email.LastIndexOf('@');
        return i < 0 ? "" : email[(i + 1)..].Trim().TrimEnd('.').ToLowerInvariant();
    }

    // ------------------------------------------------------------------ eingebaute Datenbank

    /// <summary>Domain → emailProvider-Element aus allen eingebetteten ISPDB-Dateien.</summary>
    static Dictionary<string, XElement> Index
    {
        get
        {
            lock (IndexLock)
            {
                if (_index != null) return _index;
                var map = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
                var asm = Assembly.GetExecutingAssembly();
                foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("ispdb/")))
                {
                    try
                    {
                        using var s = asm.GetManifestResourceStream(name)!;
                        var p = XDocument.Load(s).Root?.Element("emailProvider");
                        if (p == null) continue;
                        foreach (var d in p.Elements("domain"))
                            map.TryAdd(d.Value.Trim(), p);
                    }
                    catch { /* eine defekte Datei darf die anderen nicht blockieren */ }
                }
                return _index = map;
            }
        }
    }

    public static int KnownDomains => Index.Count;

    static SecurityMode? Sec(string? socketType) => socketType?.Trim().ToUpperInvariant() switch
    {
        "SSL" => SecurityMode.Ssl,
        "STARTTLS" => SecurityMode.StartTls,
        _ => null // „plain“ (unverschlüsselt) wird nie automatisch übernommen
    };

    static string User(string? pattern, string email)
    {
        var at = email.IndexOf('@');
        var local = at < 0 ? email : email[..at];
        var domain = Domain(email);
        if (string.IsNullOrWhiteSpace(pattern)) return email;
        return pattern.Trim()
            .Replace("%EMAILADDRESS%", email)
            .Replace("%EMAILLOCALPART%", local)
            .Replace("%EMAILDOMAIN%", domain);
    }

    /// <summary>Wählt den besten Server: verschlüsselt (SSL vor STARTTLS) und mit Passwort-Anmeldung.</summary>
    static (ServerSettings? Server, bool OAuthOnly) Pick(IEnumerable<XElement> servers, string email)
    {
        var candidates = servers
            .Select(x => new
            {
                Host = x.Element("hostname")?.Value.Trim() ?? "",
                Port = int.TryParse(x.Element("port")?.Value, out var p) ? p : 0,
                Sec = Sec(x.Element("socketType")?.Value),
                User = x.Element("username")?.Value,
                Auth = x.Elements("authentication").Select(a => a.Value.Trim()).ToList()
            })
            .Where(c => c.Host.Length > 0 && c.Port > 0 && c.Sec != null && !c.Host.Contains('%'))
            .ToList();
        if (candidates.Count == 0) return (null, false);

        static bool Password(List<string> auth) => auth.Count == 0 || auth.Any(a => a.StartsWith("password", StringComparison.OrdinalIgnoreCase));
        var withPassword = candidates.Where(c => Password(c.Auth)).ToList();
        var pool = withPassword.Count > 0 ? withPassword : candidates;
        var best = pool.OrderBy(c => c.Sec == SecurityMode.Ssl ? 0 : 1).First();
        var oauthOnly = withPassword.Count == 0 &&
                        candidates.All(c => c.Auth.Any(a => a.Equals("OAuth2", StringComparison.OrdinalIgnoreCase)));
        return (new ServerSettings(best.Host, best.Port, best.Sec!.Value, User(best.User, email)), oauthOnly);
    }

    static AutoConfigResult? FromProvider(XElement p, string email, string source)
    {
        var (imap, oauthImap) = Pick(p.Elements("incomingServer").Where(x => (string?)x.Attribute("type") == "imap"), email);
        var (smtp, _) = Pick(p.Elements("outgoingServer").Where(x => (string?)x.Attribute("type") == "smtp"), email);
        if (imap == null || smtp == null) return null;
        var name = p.Element("displayName")?.Value.Trim();
        if (string.IsNullOrEmpty(name)) name = (string?)p.Attribute("id") ?? Domain(email);
        return new AutoConfigResult(imap, smtp, name, source, OAuthOnly: oauthImap);
    }

    static AutoConfigResult? FromXml(string xml, string email, string source)
    {
        try
        {
            var p = XDocument.Parse(xml).Root?.Element("emailProvider");
            return p == null ? null : FromProvider(p, email, source);
        }
        catch { return null; }
    }

    static AutoConfigResult? Builtin(string domain, string email, string source)
    {
        if (Index.TryGetValue(domain, out var p) && FromProvider(p, email, source) is { } r) return r;
        return Providers.Lookup(domain, email, source);
    }

    // ------------------------------------------------------------------ Online-Quellen

    static async Task<string?> GetAsync(string url, CancellationToken ct)
    {
        try
        {
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var type = resp.Content.Headers.ContentType?.MediaType ?? "";
            var text = await resp.Content.ReadAsStringAsync(ct);
            return type.Contains("xml") || text.TrimStart().StartsWith("<") ? text : null;
        }
        catch { return null; }
    }

    static async Task<AutoConfigResult?> ProviderSelfAsync(string domain, string email, CancellationToken ct)
    {
        var e = Uri.EscapeDataString(email);
        foreach (var url in new[]
                 {
                     $"https://autoconfig.{domain}/mail/config-v1.1.xml?emailaddress={e}",
                     $"https://{domain}/.well-known/autoconfig/mail/config-v1.1.xml?emailaddress={e}"
                 })
        {
            if (await GetAsync(url, ct) is { } xml && FromXml(xml, email, "Angaben des Anbieters") is { } r) return r;
        }
        return null;
    }

    static async Task<AutoConfigResult?> OnlineIspdbAsync(string domain, string email, CancellationToken ct) =>
        await GetAsync("https://autoconfig.thunderbird.net/v1.1/" + Uri.EscapeDataString(domain), ct) is { } xml
            ? FromXml(xml, email, "Online-Anbieterdatenbank")
            : null;

    /// <summary>Basis-Domains eines MX-Hosts, z. B. „mx00.ionos.de“ → „ionos.de“.</summary>
    static IEnumerable<string> BaseDomains(string host)
    {
        var parts = host.TrimEnd('.').ToLowerInvariant().Split('.');
        for (var n = Math.Min(parts.Length - 1, 4); n >= 2; n--)
            yield return string.Join('.', parts[^n..]);
    }

    static async Task<List<string>> MxHostsAsync(string domain, CancellationToken ct)
    {
        try
        {
            var dns = new LookupClient(new LookupClientOptions { Timeout = TimeSpan.FromSeconds(4), Retries = 1, UseCache = true });
            var r = await dns.QueryAsync(domain, QueryType.MX, cancellationToken: ct);
            return r.Answers.MxRecords().OrderBy(m => m.Preference).Select(m => m.Exchange.Value.TrimEnd('.')).ToList();
        }
        catch { return new List<string>(); }
    }

    // ------------------------------------------------------------------ Ausprobieren

    static async Task<bool> TryImapAsync(string host, int port, SecureSocketOptions opt, CancellationToken ct)
    {
        try
        {
            using var c = new ImapClient { Timeout = 6000, CheckCertificateRevocation = false };
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(7));
            await c.ConnectAsync(host, port, opt, cts.Token);
            await c.DisconnectAsync(true, CancellationToken.None);
            return true;
        }
        catch { return false; }
    }

    static async Task<bool> TrySmtpAsync(string host, int port, SecureSocketOptions opt, CancellationToken ct)
    {
        try
        {
            using var c = new SmtpClient { Timeout = 6000, CheckCertificateRevocation = false };
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(7));
            await c.ConnectAsync(host, port, opt, cts.Token);
            await c.DisconnectAsync(true, CancellationToken.None);
            return true;
        }
        catch { return false; }
    }

    /// <summary>Probiert übliche Servernamen mit echter, verschlüsselter Verbindung (Zertifikat muss passen).</summary>
    /// <remarks>Zertifikatskette und Servername werden geprüft; nur die Online-Widerrufsprüfung entfällt, damit eine
    /// langsame Sperrlisten-Abfrage die Erkennung nicht scheitern lässt. Die echte Verbindung später prüft vollständig.</remarks>
    static async Task<AutoConfigResult?> GuessAsync(string domain, string email, CancellationToken ct)
    {
        var imapTries = new[] { "imap." + domain, "mail." + domain, domain }
            .SelectMany(h => new[] { (h, 993, SecureSocketOptions.SslOnConnect, SecurityMode.Ssl), (h, 143, SecureSocketOptions.StartTls, SecurityMode.StartTls) });
        var smtpTries = new[] { "smtp." + domain, "mail." + domain, domain }
            .SelectMany(h => new[] { (h, 465, SecureSocketOptions.SslOnConnect, SecurityMode.Ssl), (h, 587, SecureSocketOptions.StartTls, SecurityMode.StartTls) });

        // Alle Varianten gleichzeitig probieren, dann die erste (bevorzugte) erfolgreiche nehmen
        var imapList = imapTries.ToList();
        var smtpList = smtpTries.ToList();
        var imapOk = await Task.WhenAll(imapList.Select(t => TryImapAsync(t.Item1, t.Item2, t.Item3, ct)));
        var i = Array.IndexOf(imapOk, true);
        if (i < 0) return null;
        var smtpOk = await Task.WhenAll(smtpList.Select(t => TrySmtpAsync(t.Item1, t.Item2, t.Item3, ct)));
        var j = Array.IndexOf(smtpOk, true);
        if (j < 0) return null;
        var imap = new ServerSettings(imapList[i].Item1, imapList[i].Item2, imapList[i].Item4, email);
        var smtp = new ServerSettings(smtpList[j].Item1, smtpList[j].Item2, smtpList[j].Item4, email);
        return new AutoConfigResult(imap, smtp, domain, "durch Ausprobieren gefunden",
            Hint: "Die Server wurden durch Ausprobieren gefunden – bitte mit „Verbindung testen“ prüfen.");
    }

    // ------------------------------------------------------------------ Gesamtablauf

    public static async Task<AutoConfigResult?> FindAsync(string email, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        email = email.Trim();
        var domain = Domain(email);
        if (domain.Length == 0 || !domain.Contains('.')) return null;

        if (Providers.IsMicrosoftDomain(domain))
            return new AutoConfigResult(null, null, "Microsoft", "Anbieter-Datenbank", IsMicrosoft: true);

        // 1. eingebaute Datenbank (offline, sofort)
        var r = await Task.Run(() => Builtin(domain, email, "Anbieter-Datenbank"), ct);
        if (r != null) return Finish(r, domain);

        // 2. Selbstauskunft des Anbieters
        progress?.Report("Frage den E-Mail-Anbieter nach seinen Servern …");
        r = await ProviderSelfAsync(domain, email, ct);
        if (r != null) return Finish(r, domain);

        // 3. aktuelle Online-Datenbank
        progress?.Report("Suche in der Online-Anbieterdatenbank …");
        r = await OnlineIspdbAsync(domain, email, ct);
        if (r != null) return Finish(r, domain);

        // 4. Wer nimmt die E-Mails der Domain an? (MX-Eintrag)
        progress?.Report("Prüfe, bei welchem Anbieter die Domain liegt …");
        foreach (var mx in await MxHostsAsync(domain, ct))
        {
            if (MicrosoftMx.Any(m => mx.EndsWith(m, StringComparison.OrdinalIgnoreCase)))
                return new AutoConfigResult(null, null, "Microsoft 365", "MX-Eintrag der Domain", IsMicrosoft: true);
            foreach (var b in BaseDomains(mx))
            {
                r = Builtin(b, email, $"Anbieter-Datenbank (Domain liegt bei {b})") ?? await OnlineIspdbAsync(b, email, ct);
                if (r != null) return Finish(r with { Source = $"Anbieter-Datenbank (Domain liegt bei {b})" }, b);
            }
        }

        // 5. Ausprobieren
        progress?.Report("Probiere übliche Servernamen aus …");
        return await GuessAsync(domain, email, ct);
    }

    static AutoConfigResult Finish(AutoConfigResult r, string domain)
    {
        var hint = Providers.HintFor(domain) ?? r.Hint;
        if (r.OAuthOnly)
            hint = (hint == null ? "" : hint + " ") +
                   "Dieser Anbieter verlangt eine Browser-Anmeldung; mit einem App-Passwort des Anbieters funktioniert IMAP meist trotzdem.";
        return r with { Hint = hint, SaveSent = Providers.SaveSentFor(domain) };
    }
}
