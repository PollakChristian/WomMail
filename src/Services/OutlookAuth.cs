using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using WomMail.Models;

namespace WomMail.Services;

/// <summary>
/// Anmeldung an Outlook.com / Microsoft 365 per OAuth2 (moderne Authentifizierung).
/// Die Tokens werden verschlüsselt (DPAPI) unter %APPDATA%\WomMail\msal.cache gespeichert.
/// </summary>
public static class OutlookAuth
{
    public const string ImapHost = "outlook.office365.com";
    public const string SmtpHost = "smtp.office365.com";

    static readonly string[] Scopes =
    {
        "https://outlook.office.com/IMAP.AccessAsUser.All",
        "https://outlook.office.com/SMTP.Send"
    };

    static IPublicClientApplication? _app;
    static string? _appClientId;
    static readonly SemaphoreSlim Lock = new(1, 1);

    static string ClientId
    {
        get
        {
            var id = Storage.Settings.OutlookClientId.Trim();
            if (string.IsNullOrEmpty(id))
                throw new InvalidOperationException(
                    "Für Outlook-Konten fehlt die App-ID (Client-ID). Bitte unter Einstellungen eintragen – siehe Anleitung.");
            return id;
        }
    }

    static async Task<IPublicClientApplication> AppAsync()
    {
        var id = ClientId;
        if (_app != null && _appClientId == id) return _app;

        var app = PublicClientApplicationBuilder.Create(id)
            .WithAuthority("https://login.microsoftonline.com/common")
            .WithRedirectUri("http://localhost")
            .Build();

        Directory.CreateDirectory(Storage.Dir);
        var props = new StorageCreationPropertiesBuilder("msal.cache", Storage.Dir).Build();
        var helper = await MsalCacheHelper.CreateAsync(props);
        helper.RegisterCache(app.UserTokenCache);

        _app = app;
        _appClientId = id;
        return app;
    }

    /// <summary>Öffnet den Browser zur Microsoft-Anmeldung.</summary>
    public static async Task<(string Email, string AccountId)> SignInAsync(string? loginHint)
    {
        var app = await AppAsync();
        var builder = app.AcquireTokenInteractive(Scopes)
            .WithPrompt(Prompt.SelectAccount)
            .WithUseEmbeddedWebView(false);
        if (!string.IsNullOrWhiteSpace(loginHint)) builder = builder.WithLoginHint(loginHint);
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var r = await builder.ExecuteAsync(cts.Token);
        return (r.Account.Username, r.Account.HomeAccountId.Identifier);
    }

    public static async Task<string> GetTokenAsync(MailAccount acc)
    {
        await Lock.WaitAsync();
        try
        {
            var app = await AppAsync();
            IAccount? account = null;
            if (!string.IsNullOrEmpty(acc.MsalAccountId))
                account = await app.GetAccountAsync(acc.MsalAccountId);
            account ??= (await app.GetAccountsAsync())
                .FirstOrDefault(a => string.Equals(a.Username, acc.Email, StringComparison.OrdinalIgnoreCase));

            if (account != null)
            {
                try { return (await app.AcquireTokenSilent(Scopes, account).ExecuteAsync()).AccessToken; }
                catch (MsalUiRequiredException) { /* erneute Anmeldung nötig */ }
            }

            var builder = app.AcquireTokenInteractive(Scopes).WithUseEmbeddedWebView(false);
            builder = account != null ? builder.WithAccount(account) : builder.WithLoginHint(acc.Email);
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var r = await builder.ExecuteAsync(cts.Token);
            acc.MsalAccountId = r.Account.HomeAccountId.Identifier;
            return r.AccessToken;
        }
        finally { Lock.Release(); }
    }

    public static async Task SignOutAsync(MailAccount acc)
    {
        try
        {
            if (string.IsNullOrEmpty(acc.MsalAccountId) || string.IsNullOrEmpty(Storage.Settings.OutlookClientId)) return;
            var app = await AppAsync();
            var account = await app.GetAccountAsync(acc.MsalAccountId);
            if (account != null) await app.RemoveAsync(account);
        }
        catch { }
    }
}
