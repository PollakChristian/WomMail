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
    }

    static void SelectSec(System.Windows.Controls.ComboBox box, SecurityMode m) =>
        box.SelectedIndex = Array.FindIndex(SecOptions, o => o.Mode == m);

    static SecurityMode SecOf(System.Windows.Controls.ComboBox box) =>
        box.SelectedIndex >= 0 ? SecOptions[box.SelectedIndex].Mode : SecurityMode.Ssl;

    void EmailBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_acc.Kind != AccountKind.Imap) return;
        var email = EmailBox.Text.Trim();
        if (string.IsNullOrEmpty(email)) return;

        if (string.IsNullOrWhiteSpace(UserBox.Text)) UserBox.Text = email;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = email;

        // Servereinstellungen nur vorschlagen, solange noch nichts eingetragen ist
        if (!string.IsNullOrWhiteSpace(ImapHostBox.Text) && !Providers.IsMicrosoft(email)) return;
        var tmp = new MailAccount { Email = email };
        var hint = Providers.Apply(tmp);
        if (!Providers.IsMicrosoft(email))
        {
            ImapHostBox.Text = tmp.ImapHost; ImapPortBox.Text = tmp.ImapPort.ToString(); SelectSec(ImapSecBox, tmp.ImapSecurity);
            SmtpHostBox.Text = tmp.SmtpHost; SmtpPortBox.Text = tmp.SmtpPort.ToString(); SelectSec(SmtpSecBox, tmp.SmtpSecurity);
            SaveSentBox.IsChecked = tmp.SaveSentCopy;
        }
        HintText.Text = hint ?? "";
        HintBorder.Visibility = string.IsNullOrEmpty(hint) ? Visibility.Collapsed : Visibility.Visible;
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
