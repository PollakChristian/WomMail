using WomMail.Models;

namespace WomMail.Services;

/// <summary>Bekannte Anbieter: Servereinstellungen werden anhand der E-Mail-Adresse vorausgefüllt.</summary>
public static class Providers
{
    record P(string Imap, int ImapPort, SecurityMode ImapSec, string Smtp, int SmtpPort, SecurityMode SmtpSec, bool SaveSent = true, string? Hint = null);

    static readonly P Gmx = new("imap.gmx.net", 993, SecurityMode.Ssl, "mail.gmx.net", 587, SecurityMode.StartTls,
        Hint: "Bei GMX muss „POP3/IMAP-Abruf“ in den GMX-Einstellungen aktiviert sein.");
    static readonly P WebDe = new("imap.web.de", 993, SecurityMode.Ssl, "smtp.web.de", 587, SecurityMode.StartTls,
        Hint: "Bei WEB.DE muss „POP3/IMAP-Abruf“ in den WEB.DE-Einstellungen aktiviert sein.");
    static readonly P Gmail = new("imap.gmail.com", 993, SecurityMode.Ssl, "smtp.gmail.com", 465, SecurityMode.Ssl, false,
        "Gmail benötigt ein App-Passwort (Google-Konto → Sicherheit → App-Passwörter).");
    static readonly P ICloud = new("imap.mail.me.com", 993, SecurityMode.Ssl, "smtp.mail.me.com", 587, SecurityMode.StartTls, true,
        "iCloud benötigt ein app-spezifisches Passwort (appleid.apple.com).");
    static readonly P Yahoo = new("imap.mail.yahoo.com", 993, SecurityMode.Ssl, "smtp.mail.yahoo.com", 465, SecurityMode.Ssl, true,
        "Yahoo benötigt ein App-Passwort.");

    static readonly Dictionary<string, P> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gmx.de"] = Gmx, ["gmx.net"] = Gmx, ["gmx.at"] = Gmx, ["gmx.ch"] = Gmx,
        ["web.de"] = WebDe,
        ["t-online.de"] = new("secureimap.t-online.de", 993, SecurityMode.Ssl, "securesmtp.t-online.de", 465, SecurityMode.Ssl,
            Hint: "T-Online benötigt das separate E-Mail-Passwort aus dem Kundencenter."),
        ["gmail.com"] = Gmail, ["googlemail.com"] = Gmail, ["google.com"] = Gmail,
        ["icloud.com"] = ICloud, ["me.com"] = ICloud, ["mac.com"] = ICloud,
        ["yahoo.com"] = Yahoo, ["yahoo.de"] = Yahoo,
        ["freenet.de"] = new("mx.freenet.de", 993, SecurityMode.Ssl, "mx.freenet.de", 587, SecurityMode.StartTls),
        ["posteo.de"] = new("posteo.de", 993, SecurityMode.Ssl, "posteo.de", 587, SecurityMode.StartTls),
        ["mailbox.org"] = new("imap.mailbox.org", 993, SecurityMode.Ssl, "smtp.mailbox.org", 465, SecurityMode.Ssl),
        ["aol.com"] = new("imap.aol.com", 993, SecurityMode.Ssl, "smtp.aol.com", 465, SecurityMode.Ssl),
        ["vodafone.de"] = new("imap.vodafonemail.de", 993, SecurityMode.Ssl, "smtp.vodafonemail.de", 587, SecurityMode.StartTls),
        ["arcor.de"] = new("imap.vodafonemail.de", 993, SecurityMode.Ssl, "smtp.vodafonemail.de", 587, SecurityMode.StartTls),
        ["ionos.com"] = new("imap.ionos.de", 993, SecurityMode.Ssl, "smtp.ionos.de", 587, SecurityMode.StartTls),
        ["ionos.de"] = new("imap.ionos.de", 993, SecurityMode.Ssl, "smtp.ionos.de", 587, SecurityMode.StartTls),
        ["strato.de"] = new("imap.strato.de", 993, SecurityMode.Ssl, "smtp.strato.de", 465, SecurityMode.Ssl),
    };

    static readonly string[] MicrosoftDomains = { "outlook.com", "outlook.de", "hotmail.com", "hotmail.de", "live.com", "live.de", "msn.com" };

    public static bool IsMicrosoftDomain(string domain) =>
        MicrosoftDomains.Contains(domain, StringComparer.OrdinalIgnoreCase);

    public static bool IsMicrosoft(string email) => IsMicrosoftDomain(AutoConfig.Domain(email));

    /// <summary>Eintrag aus WomMails eigener Liste (ergänzt die Anbieter-Datenbank, z. B. IONOS, Vodafone).</summary>
    public static AutoConfigResult? Lookup(string domain, string email, string source) =>
        Known.TryGetValue(domain, out var p)
            ? new AutoConfigResult(new ServerSettings(p.Imap, p.ImapPort, p.ImapSec, email),
                                   new ServerSettings(p.Smtp, p.SmtpPort, p.SmtpSec, email), domain, source)
            : null;

    /// <summary>Wichtiger Hinweis zum Anbieter (z. B. App-Passwort nötig).</summary>
    public static string? HintFor(string domain) => Known.TryGetValue(domain, out var p) ? p.Hint : null;

    /// <summary>Manche Anbieter legen gesendete E-Mails selbst im Ordner „Gesendet“ ab (Gmail).</summary>
    public static bool SaveSentFor(string domain) => !Known.TryGetValue(domain, out var p) || p.SaveSent;
}
