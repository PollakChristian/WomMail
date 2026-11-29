using System.Net.Sockets;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Search;
using MailKit.Security;
using MimeKit;
using WomMail.Models;

namespace WomMail.Services;

/// <summary>Eine IMAP-Verbindung pro Konto, Zugriffe werden nacheinander ausgeführt.</summary>
public sealed class MailboxClient : IDisposable
{
    public MailAccount Account { get; }
    readonly SemaphoreSlim _lock = new(1, 1);
    ImapClient? _imap;

    public List<FolderInfo> Folders { get; private set; } = new();

    public MailboxClient(MailAccount account) => Account = account;

    public FolderInfo? FolderOf(FolderRole role) => Folders.FirstOrDefault(f => f.Role == role);

    static SecureSocketOptions Opt(SecurityMode s) => s switch
    {
        SecurityMode.Ssl => SecureSocketOptions.SslOnConnect,
        SecurityMode.StartTls => SecureSocketOptions.StartTls,
        _ => SecureSocketOptions.None
    };

    static async Task AuthenticateAsync(MailService svc, MailAccount a, CancellationToken ct)
    {
        if (a.Kind == AccountKind.Outlook)
        {
            var token = await OutlookAuth.GetTokenAsync(a);
            await svc.AuthenticateAsync(new SaslMechanismOAuth2(a.Email, token), ct);
        }
        else
        {
            var user = string.IsNullOrWhiteSpace(a.UserName) ? a.Email : a.UserName;
            await svc.AuthenticateAsync(user, Secret.Unprotect(a.ProtectedPassword), ct);
        }
    }

    async Task<ImapClient> ConnectAsync(CancellationToken ct)
    {
        if (_imap is { IsConnected: true, IsAuthenticated: true }) return _imap;
        _imap?.Dispose();
        _imap = null;
        var c = new ImapClient { Timeout = 30000 };
        await c.ConnectAsync(Account.ImapHost, Account.ImapPort, Opt(Account.ImapSecurity), ct);
        await AuthenticateAsync(c, Account, ct);
        _imap = c;
        return c;
    }

    async Task<T> Run<T>(Func<ImapClient, Task<T>> action, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            try { return await action(await ConnectAsync(ct)); }
            catch (Exception ex) when (ex is IOException or SocketException or ServiceNotConnectedException
                                           or ImapProtocolException or ServiceNotAuthenticatedException)
            {
                // Verbindung abgerissen (z. B. nach Standby) -> einmal neu verbinden
                _imap?.Dispose();
                _imap = null;
                return await action(await ConnectAsync(ct));
            }
        }
        finally { _lock.Release(); }
    }

    Task Run(Func<ImapClient, Task> action) => Run<bool>(async c => { await action(c); return true; });

    // ------------------------------------------------------------ Ordner

    static readonly Dictionary<FolderRole, string[]> RoleNames = new()
    {
        [FolderRole.Sent] = new[] { "sent", "sent items", "sent messages", "sent mail", "gesendet", "gesendete elemente", "gesendete objekte", "gesendete nachrichten" },
        [FolderRole.Drafts] = new[] { "drafts", "draft", "entwürfe", "entwurf" },
        [FolderRole.Trash] = new[] { "trash", "deleted items", "deleted messages", "papierkorb", "gelöschte elemente", "gelöschte objekte", "bin" },
        [FolderRole.Junk] = new[] { "junk", "spam", "junk-e-mail", "junk e-mail", "junk email", "spamverdacht", "bulk mail" },
        [FolderRole.Archive] = new[] { "archive", "archiv", "all mail", "alle nachrichten" },
    };

    static readonly Dictionary<FolderRole, string> RoleLabels = new()
    {
        [FolderRole.Inbox] = "Posteingang",
        [FolderRole.Drafts] = "Entwürfe",
        [FolderRole.Sent] = "Gesendet",
        [FolderRole.Archive] = "Archiv",
        [FolderRole.Junk] = "Spam",
        [FolderRole.Trash] = "Papierkorb",
    };

    static FolderRole RoleOf(IMailFolder f)
    {
        var a = f.Attributes;
        if (a.HasFlag(FolderAttributes.Sent)) return FolderRole.Sent;
        if (a.HasFlag(FolderAttributes.Drafts)) return FolderRole.Drafts;
        if (a.HasFlag(FolderAttributes.Trash)) return FolderRole.Trash;
        if (a.HasFlag(FolderAttributes.Junk)) return FolderRole.Junk;
        if (a.HasFlag(FolderAttributes.Archive)) return FolderRole.Archive;
        var n = f.Name.ToLowerInvariant();
        foreach (var (role, names) in RoleNames)
            if (names.Contains(n)) return role;
        return FolderRole.Other;
    }

    public Task<List<FolderInfo>> LoadFoldersAsync() => Run(async c =>
    {
        var ns = c.PersonalNamespaces.Count > 0 ? c.PersonalNamespaces[0] : new FolderNamespace('/', "");
        var all = await c.GetFoldersAsync(ns, false);

        var special = new List<FolderInfo> { new(c.Inbox.FullName, RoleLabels[FolderRole.Inbox], FolderRole.Inbox, 0) };
        var other = new List<FolderInfo>();
        var used = new HashSet<FolderRole> { FolderRole.Inbox };

        foreach (var f in all)
        {
            if (f.FullName.Equals(c.Inbox.FullName, StringComparison.OrdinalIgnoreCase)) continue;
            if (f.Attributes.HasFlag(FolderAttributes.NonExistent) || f.Attributes.HasFlag(FolderAttributes.NoSelect)) continue;

            var role = RoleOf(f);
            if (role != FolderRole.Other && used.Add(role))
            {
                special.Add(new FolderInfo(f.FullName, RoleLabels[role], role, 0));
                continue;
            }

            var rel = f.FullName;
            if (!string.IsNullOrEmpty(ns.Path) && rel.StartsWith(ns.Path)) rel = rel[ns.Path.Length..];
            if (rel.StartsWith("INBOX" + f.DirectorySeparator, StringComparison.OrdinalIgnoreCase)) rel = rel[6..];
            var depth = Math.Min(3, rel.Count(ch => ch == f.DirectorySeparator));
            other.Add(new FolderInfo(f.FullName, f.Name, FolderRole.Other, depth));
        }

        Folders = special.OrderBy(f => f.Role)
            .Concat(other.OrderBy(f => f.FullName, StringComparer.CurrentCultureIgnoreCase))
            .ToList();
        return Folders;
    });

    public Task<int> GetUnreadAsync(string folder) => Run(async c =>
    {
        var f = await c.GetFolderAsync(folder);
        if (f.IsOpen) return (await f.SearchAsync(SearchQuery.NotSeen)).Count;
        await f.StatusAsync(StatusItems.Unread);
        return f.Unread;
    });

    // ------------------------------------------------------------ Nachrichten

    public Task<List<MailHeader>> GetHeadersAsync(FolderInfo folder, int max = 200) => Run(async c =>
    {
        var f = await c.GetFolderAsync(folder.FullName);
        await f.OpenAsync(FolderAccess.ReadOnly);
        if (f.Count == 0) return new List<MailHeader>();

        var start = Math.Max(0, f.Count - max);
        var items = MessageSummaryItems.UniqueId | MessageSummaryItems.Envelope | MessageSummaryItems.Flags
                    | MessageSummaryItems.InternalDate | MessageSummaryItems.BodyStructure;
        var sums = await f.FetchAsync(start, -1, items);
        var showTo = folder.Role is FolderRole.Sent or FolderRole.Drafts;

        return sums.Select(s =>
        {
            var env = s.Envelope;
            var who = (showTo ? env?.To.Mailboxes.FirstOrDefault() : env?.From.Mailboxes.FirstOrDefault());
            return new MailHeader
            {
                Uid = s.UniqueId.Id,
                Who = who == null ? "(unbekannt)" : (string.IsNullOrWhiteSpace(who.Name) ? who.Address : who.Name),
                WhoAddress = who?.Address ?? "",
                Subject = string.IsNullOrWhiteSpace(env?.Subject) ? "(kein Betreff)" : env!.Subject,
                Date = env?.Date ?? s.InternalDate ?? DateTimeOffset.Now,
                HasAttachments = s.Attachments?.Any() == true,
                Flagged = s.Flags?.HasFlag(MessageFlags.Flagged) == true,
                Seen = s.Flags?.HasFlag(MessageFlags.Seen) == true,
            };
        }).OrderByDescending(h => h.Date).ToList();
    });

    public Task<MimeMessage> GetMessageAsync(FolderInfo folder, uint uid, bool markSeen) => Run(async c =>
    {
        var f = await c.GetFolderAsync(folder.FullName);
        await f.OpenAsync(markSeen ? FolderAccess.ReadWrite : FolderAccess.ReadOnly);
        var id = new UniqueId(uid);
        var msg = await f.GetMessageAsync(id);
        if (markSeen)
            await f.StoreAsync(id, new StoreFlagsRequest(StoreAction.Add, MessageFlags.Seen) { Silent = true });
        return msg;
    });

    public Task SetSeenAsync(FolderInfo folder, uint uid, bool seen) => Run(async c =>
    {
        var f = await c.GetFolderAsync(folder.FullName);
        await f.OpenAsync(FolderAccess.ReadWrite);
        await f.StoreAsync(new UniqueId(uid),
            new StoreFlagsRequest(seen ? StoreAction.Add : StoreAction.Remove, MessageFlags.Seen) { Silent = true });
    });

    /// <summary>Verschiebt in den Papierkorb, bzw. löscht endgültig, wenn sie schon dort liegt.</summary>
    public Task DeleteAsync(FolderInfo folder, uint uid) => Run(async c =>
    {
        var f = await c.GetFolderAsync(folder.FullName);
        await f.OpenAsync(FolderAccess.ReadWrite);
        var id = new UniqueId(uid);
        var trash = FolderOf(FolderRole.Trash);
        if (trash != null && folder.Role != FolderRole.Trash)
        {
            var t = await c.GetFolderAsync(trash.FullName);
            await f.MoveToAsync(id, t);
        }
        else
        {
            await f.StoreAsync(id, new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted) { Silent = true });
            if (c.Capabilities.HasFlag(ImapCapabilities.UidPlus)) await f.ExpungeAsync(new[] { id });
            else await f.ExpungeAsync();
        }
    });

    // ------------------------------------------------------------ Senden

    public async Task SendAsync(MimeMessage message)
    {
        using (var smtp = new SmtpClient { Timeout = 60000 })
        {
            await smtp.ConnectAsync(Account.SmtpHost, Account.SmtpPort, Opt(Account.SmtpSecurity));
            await AuthenticateAsync(smtp, Account, CancellationToken.None);
            await smtp.SendAsync(message);
            await smtp.DisconnectAsync(true);
        }

        var sent = FolderOf(FolderRole.Sent);
        if (Account.SaveSentCopy && sent != null)
        {
            try
            {
                await Run(async c =>
                {
                    var f = await c.GetFolderAsync(sent.FullName);
                    await f.AppendAsync(new AppendRequest(message, MessageFlags.Seen));
                });
            }
            catch { /* Mail ist verschickt – Kopie ist nicht kritisch */ }
        }
    }

    /// <summary>Prüft IMAP und SMTP mit den eingegebenen Daten.</summary>
    public static async Task TestAsync(MailAccount a)
    {
        using (var imap = new ImapClient { Timeout = 20000 })
        {
            await imap.ConnectAsync(a.ImapHost, a.ImapPort, Opt(a.ImapSecurity));
            await AuthenticateAsync(imap, a, CancellationToken.None);
            await imap.DisconnectAsync(true);
        }
        using (var smtp = new SmtpClient { Timeout = 20000 })
        {
            await smtp.ConnectAsync(a.SmtpHost, a.SmtpPort, Opt(a.SmtpSecurity));
            await AuthenticateAsync(smtp, a, CancellationToken.None);
            await smtp.DisconnectAsync(true);
        }
    }

    public static string Friendly(Exception ex) => ex switch
    {
        AuthenticationException => "Anmeldung fehlgeschlagen – bitte Benutzername und Passwort prüfen (ggf. App-Passwort verwenden).",
        SocketException => "Server nicht erreichbar – bitte Internetverbindung und Servernamen prüfen.",
        SslHandshakeException => "Sichere Verbindung fehlgeschlagen – bitte Port und Verschlüsselung prüfen.",
        OperationCanceledException or TimeoutException => "Zeitüberschreitung – der Server antwortet nicht.",
        Microsoft.Identity.Client.MsalException m => "Microsoft-Anmeldung: " + m.Message,
        _ => ex.Message
    };

    public void Dispose()
    {
        try { _imap?.Dispose(); } catch { }
    }
}
