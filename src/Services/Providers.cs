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
        ["gmail.com"] = Gmail, ["googlemail.com"] = Gmail,
        ["icloud.com"] = ICloud, ["me.com"] = ICloud, ["mac.com"] = ICloud,
        ["yahoo.com"] = Yahoo, ["yahoo.de"] = Yahoo,
        ["freenet.de"] = new("mx.freenet.de", 993, SecurityMode.Ssl, "mx.freenet.de", 587, SecurityMode.StartTls),
        ["posteo.de"] = new("posteo.de", 993, SecurityMode.Ssl, "posteo.de", 587, SecurityMode.StartTls),
        ["mailbox.org"] = new("imap.mailbox.org", 993, SecurityMode.Ssl, "smtp.mailbox.org", 465, SecurityMode.Ssl),
        ["aol.com"] = new("imap.aol.com", 993, SecurityMode.Ssl, "smtp.aol.com", 465, SecurityMode.Ssl),
        ["vodafone.de"] = new("imap.vodafonemail.de", 993, SecurityMode.Ssl, "smtp.vodafonemail.de", 587, SecurityMode.StartTls),
        ["arcor.de"] = new("imap.vodafonemail.de", 993, SecurityMode.Ssl, "smtp.vodafonemail.de", 587, SecurityMode.StartTls),
        ["ionos.de"] = new("imap.ionos.de", 993, SecurityMode.Ssl, "smtp.ionos.de", 587, SecurityMode.StartTls),
        ["strato.de"] = new("imap.strato.de", 993, SecurityMode.Ssl, "smtp.strato.de", 465, SecurityMode.Ssl),
    };

    static readonly string[] MicrosoftDomains = { "outlook.com", "outlook.de", "hotmail.com", "hotmail.de", "live.com", "live.de", "msn.com" };

    public static bool IsMicrosoft(string email) =>
        MicrosoftDomains.Contains(Domain(email), StringComparer.OrdinalIgnoreCase);

    static string Domain(string email)
    {
        var i = email.LastIndexOf('@');
        return i < 0 ? "" : email[(i + 1)..].Trim().ToLowerInvariant();
    }

    /// <summary>Füllt Server-Einstellungen aus. Gibt einen Hinweistext zurück (oder null).</summary>
    public static string? Apply(MailAccount a)
    {
        var d = Domain(a.Email);
        if (d == "") return null;
        if (Known.TryGetValue(d, out var p))
        {
            a.ImapHost = p.Imap; a.ImapPort = p.ImapPort; a.ImapSecurity = p.ImapSec;
            a.SmtpHost = p.Smtp; a.SmtpPort = p.SmtpPort; a.SmtpSecurity = p.SmtpSec;
            a.SaveSentCopy = p.SaveSent;
            return p.Hint;
        }
        if (IsMicrosoft(a.Email))
            return "Dies ist eine Microsoft-Adresse – bitte als „Outlook-Konto“ hinzufügen.";

        // Eigene Domain: übliche Servernamen vorschlagen
        a.ImapHost = "imap." + d; a.ImapPort = 993; a.ImapSecurity = SecurityMode.Ssl;
        a.SmtpHost = "smtp." + d; a.SmtpPort = 587; a.SmtpSecurity = SecurityMode.StartTls;
        return "Servernamen wurden geraten – bitte mit den Angaben Ihres Anbieters vergleichen.";
    }
}
