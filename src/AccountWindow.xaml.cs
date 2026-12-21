using System.Windows;
using System.Windows.Media;
using WomMail.Models;
using WomMail.Services;

namespace WomMail;

public partial class AccountWindow : Window
{
    readonly MailAccount _acc;
    readonly bool _isNew;
    string? _msalId;

    public record SecOption(SecurityMode Mode, string Label);

    static readonly SecOption[] SecOptions =
    {
        new(SecurityMode.Ssl, "SSL/TLS"),
        new(SecurityMode.StartTls, "STARTTLS"),
        new(SecurityMode.None, "Keine (unsicher)"),
    };

    public AccountWindow(MailAccount acc, bool isNew)
    {
        InitializeComponent();
        _acc = acc;
        _isNew = isNew;
        _msalId = acc.MsalAccountId;

        foreach (var box in new[] { ImapSecBox, SmtpSecBox })
        {
            box.ItemsSource = SecOptions;
            box.DisplayMemberPath = nameof(SecOption.Label);
        }

        var outlook = acc.Kind == AccountKind.Outlook;
        ImapPanel.Visibility = outlook ? Visibility.Collapsed : Visibility.Visible;
        OutlookPanel.Visibility = outlook ? Visibility.Visible : Visibility.Collapsed;
        TestBtn.Visibility = outlook ? Visibility.Collapsed : Visibility.Visible;
        HeadTitle.Text = (isNew ? "Neues " : "") + (outlook ? "Outlook-Konto" : "IMAP-Konto");
        HeadSub.Text = outlook ? "Outlook.com, Hotmail, Live und Microsoft 365" : "GMX, WEB.DE, T-Online, Gmail, iCloud, eigene Domain …";

        NameBox.Text = acc.DisplayName;
        SenderBox.Text = acc.SenderName;
        EmailBox.Text = acc.Email;
        UserBox.Text = acc.UserName;
        PassBox.Password = Secret.Unprotect(acc.ProtectedPassword);
        ImapHostBox.Text = acc.ImapHost;
        ImapPortBox.Text = acc.ImapPort.ToString();
        SmtpHostBox.Text = acc.SmtpHost;
        SmtpPortBox.Text = acc.SmtpPort.ToString();
        SelectSec(ImapSecBox, acc.ImapSecurity);
        SelectSec(SmtpSecBox, acc.SmtpSecurity);
        SaveSentBox.IsChecked = acc.SaveSentCopy;
        SigBox.Text = acc.Signature;

        if (outlook)
        {
            EmailBox.IsReadOnly = true;
            EmailBox.Tag = "wird nach der Anmeldung eingetragen";
            SignInState.Text = string.IsNullOrEmpty(acc.Email) ? "Noch nicht angemeldet" : "Angemeldet als " + acc.Email;
            if (!string.IsNullOrEmpty(acc.Email)) SignInBtn.Content = "Erneut anmelden";
        }

        Loaded += (_, _) => (outlook ? (UIElement)SignInBtn : EmailBox).Focus();
        Closed += (_, _) => _detectCts?.Cancel();
    }

    static void SelectSec(System.Windows.Controls.ComboBox box, SecurityMode m) =>
        box.SelectedIndex = Array.FindIndex(SecOptions, o => o.Mode == m);

    static SecurityMode SecOf(System.Windows.Controls.ComboBox box) =>
        box.SelectedIndex >= 0 ? SecOptions[box.SelectedIndex].Mode : SecurityMode.Ssl;

    // ------------------------------------------------------------ automatische Servererkennung

    string? _detectedFor;          // für welche Adresse zuletzt gesucht wurde
    string? _autoFilledHost;       // was die Erkennung eingetragen hat (nicht von Hand geändert)
    CancellationTokenSource? _detectCts;

    async void EmailBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_acc.Kind != AccountKind.Imap) return;
        var email = EmailBox.Text.Trim();
        if (!email.Contains('@')) return;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = email;

        // Nur automatisch suchen, solange die Server leer sind oder von der Erkennung stammen
        var untouched = string.IsNullOrWhiteSpace(ImapHostBox.Text) || ImapHostBox.Text == _autoFilledHost;
        if (untouched && !string.Equals(_detectedFor, email, StringComparison.OrdinalIgnoreCase))
            await DetectAsync(email);
    }

    async void Detect_Click(object sender, RoutedEventArgs e)
    {
        var email = EmailBox.Text.Trim();
        if (!email.Contains('@'))
        {
            SetDetect("Bitte zuerst die E-Mail-Adresse eingeben.", false);
            EmailBox.Focus();
            return;
        }
        await DetectAsync(email);
    }

    async Task DetectAsync(string email)
    {
        _detectCts?.Cancel();
        var cts = _detectCts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        _detectedFor = email;
        DetectBtn.IsEnabled = false;
        DetectBusy.Visibility = Visibility.Visible;
        HintBorder.Visibility = Visibility.Collapsed;
        SetDetect("Suche Servereinstellungen …", null);

        AutoConfigResult? r = null;
        try { r = await AutoConfig.FindAsync(email, new Progress<string>(t => SetDetect(t, null)), cts.Token); }
        catch (OperationCanceledException) { if (cts != _detectCts) return; }
        catch { }
        finally
        {
            if (cts == _detectCts)
            {
                DetectBtn.IsEnabled = true;
                DetectBusy.Visibility = Visibility.Collapsed;
            }
        }
        if (cts != _detectCts) return; // inzwischen neue Suche gestartet

        if (r == null)
        {
            SetDetect("Keine Servereinstellungen gefunden – bitte die Angaben Ihres Anbieters eintragen.", false);
            return;
        }
        if (r.IsMicrosoft)
        {
            SetDetect("Microsoft-Postfach erkannt.", false);
            ShowHint("Diese Adresse liegt bei Microsoft (Outlook.com / Microsoft 365). Bitte abbrechen und als „Outlook-Konto“ hinzufügen – " +
                     "Microsoft erlaubt keine Anmeldung mit Passwort mehr.");
            return;
        }

        ImapHostBox.Text = r.Imap!.Host; ImapPortBox.Text = r.Imap.Port.ToString(); SelectSec(ImapSecBox, r.Imap.Security);
        SmtpHostBox.Text = r.Smtp!.Host; SmtpPortBox.Text = r.Smtp.Port.ToString(); SelectSec(SmtpSecBox, r.Smtp.Security);
        UserBox.Text = r.Imap.UserName;
        SaveSentBox.IsChecked = r.SaveSent;
        _autoFilledHost = r.Imap.Host;

        SetDetect($"Gefunden: {r.Provider} ({r.Source}).", true);
        if (!string.IsNullOrEmpty(r.Hint)) ShowHint(r.Hint);
    }

    void SetDetect(string text, bool? ok)
    {
        DetectState.Text = text;
        DetectState.Foreground = (Brush)FindResource(ok switch { true => "AccentDark", false => "Danger", _ => "InkSoft" });
    }

    void ShowHint(string text)
    {
        HintText.Text = text;
        HintBorder.Visibility = Visibility.Visible;
    }

    /// <summary>Überträgt die Eingaben in das Konto. Gibt eine Fehlermeldung zurück oder null.</summary>
    string? Collect(MailAccount a)
    {
        a.DisplayName = NameBox.Text.Trim();
        a.SenderName = SenderBox.Text.Trim();
        a.Signature = SigBox.Text.TrimEnd();

        if (a.Kind == AccountKind.Outlook)
        {
            if (string.IsNullOrEmpty(EmailBox.Text) || _msalId == null) return "Bitte zuerst bei Microsoft anmelden.";
            a.Email = EmailBox.Text.Trim();
            a.UserName = a.Email;
            a.MsalAccountId = _msalId;
            a.ImapHost = OutlookAuth.ImapHost; a.ImapPort = 993; a.ImapSecurity = SecurityMode.Ssl;
            a.SmtpHost = OutlookAuth.SmtpHost; a.SmtpPort = 587; a.SmtpSecurity = SecurityMode.StartTls;
            a.SaveSentCopy = false; // Microsoft legt die Kopie selbst ab
            return null;
        }

        a.Email = EmailBox.Text.Trim();
        a.UserName = UserBox.Text.Trim();
        a.ProtectedPassword = Secret.Protect(PassBox.Password);
        a.ImapHost = ImapHostBox.Text.Trim();
        a.SmtpHost = SmtpHostBox.Text.Trim();
        a.ImapSecurity = SecOf(ImapSecBox);
        a.SmtpSecurity = SecOf(SmtpSecBox);
        a.SaveSentCopy = SaveSentBox.IsChecked == true;

        if (!a.Email.Contains('@')) return "Bitte eine gültige E-Mail-Adresse eingeben.";
        if (PassBox.Password.Length == 0) return "Bitte das Passwort eingeben.";
        if (a.ImapHost.Length == 0 || a.SmtpHost.Length == 0) return "Bitte IMAP- und SMTP-Server eintragen.";
        if (!int.TryParse(ImapPortBox.Text, out var ip) || ip is < 1 or > 65535) return "Der IMAP-Port ist ungültig.";
        if (!int.TryParse(SmtpPortBox.Text, out var sp) || sp is < 1 or > 65535) return "Der SMTP-Port ist ungültig.";
        a.ImapPort = ip;
        a.SmtpPort = sp;
        return null;
    }

    async void Test_Click(object sender, RoutedEventArgs e)
    {
        var tmp = _acc.Clone();
        var err = Collect(tmp);
        if (err != null) { SetResult(err, false); return; }

        TestBtn.IsEnabled = false;
        SetResult("Verbindung wird geprüft …", null);
        try
        {
            await MailboxClient.TestAsync(tmp);
            SetResult("Alles in Ordnung – Empfang und Versand funktionieren.", true);
        }
        catch (Exception ex) { SetResult(MailboxClient.Friendly(ex), false); }
        finally { TestBtn.IsEnabled = true; }
    }

    void SetResult(string text, bool? ok)
    {
        TestResult.Text = text;
        TestResult.Foreground = ok switch
        {
            true => (Brush)FindResource("AccentDark"),
            false => (Brush)FindResource("Danger"),
            _ => (Brush)FindResource("InkSoft")
        };
    }

    async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        SignInBtn.IsEnabled = false;
        SignInState.Text = "Browser wurde geöffnet – bitte dort anmelden …";
        try
        {
            var (email, id) = await OutlookAuth.SignInAsync(EmailBox.Text);
            _msalId = id;
            EmailBox.Text = email;
            if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = "Outlook";
            SignInState.Text = "Angemeldet als " + email;
            SignInBtn.Content = "Erneut anmelden";
            Activate();
        }
        catch (Exception ex)
        {
            SignInState.Text = "Anmeldung abgebrochen.";
            MessageBox.Show(this, MailboxClient.Friendly(ex), "Microsoft-Anmeldung", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { SignInBtn.IsEnabled = true; }
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        var err = Collect(_acc);
        if (err != null)
        {
            MessageBox.Show(this, err, "Konto", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
    }
}
