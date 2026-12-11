using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using WomMail.Models;
using WomMail.Services;
using WomMail.UI;

namespace WomMail;

public partial class SettingsWindow : Window
{
    readonly ObservableCollection<MailAccount> _accounts;
    readonly List<MailAccount> _removed = new();

    public SettingsWindow()
    {
        InitializeComponent();
        var s = Storage.Settings;
        _accounts = new ObservableCollection<MailAccount>(s.Accounts.Select(a => a.Clone()));
        AccountList.ItemsSource = _accounts;
        _accounts.CollectionChanged += (_, _) => UpdateEmpty();
        UpdateEmpty();

        ClientIdBox.Text = s.OutlookClientId;
        RemoteBox.IsChecked = s.LoadRemoteImages;
        RefreshBox.SelectedItem = RefreshBox.Items.Cast<ComboBoxItem>()
            .FirstOrDefault(i => (string)i.Tag == s.RefreshMinutes.ToString()) ?? RefreshBox.Items[1];
        DataDirBox.Text = Storage.Dir;
        VersionText.Text = "Version " + (typeof(App).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");
        UpdateAuto.IsChecked = Aktualisierung.Zustand.Laden().Automatisch;
        VtKeyBox.Password = Secret.Unprotect(s.VirusTotalKey);
        VtState.Text = VtKeyBox.Password.Length > 0 ? "Eingerichtet." : "Nicht eingerichtet – geprüft wird nur mit Microsoft Defender.";
        VtState.Foreground = (System.Windows.Media.Brush)FindResource("InkSoft");
    }

    void VtSignup_Click(object sender, RoutedEventArgs e) => Shell.OpenUrl(VirusTotal.SignupUrl);

    /// <summary>Testet den Schlüssel mit der harmlosen EICAR-Testdatei (nur deren Fingerabdruck).</summary>
    async void TestVt_Click(object sender, RoutedEventArgs e)
    {
        var key = VtKeyBox.Password.Trim();
        if (key.Length == 0) { SetVtState("Bitte zuerst einen Schlüssel eintragen.", false); return; }
        SetVtState("Wird geprüft …", null);
        var r = await VirusTotal.LookupAsync(VirusTotal.EicarSha256, key);
        if (r.Verdict is ScanVerdict.Malicious or ScanVerdict.Suspicious or ScanVerdict.Clean)
            SetVtState("Der Schlüssel funktioniert.", true);
        else
            SetVtState(r.Text, false);
    }

    void SetVtState(string text, bool? ok)
    {
        VtState.Text = text;
        VtState.Foreground = (System.Windows.Media.Brush)FindResource(ok switch { true => "AccentDark", false => "Danger", _ => "InkSoft" });
    }

    void UpdateEmpty() => NoAccounts.Visibility = _accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    void AddImap_Click(object sender, RoutedEventArgs e) => Add(AccountKind.Imap);
    void AddOutlook_Click(object sender, RoutedEventArgs e) => Add(AccountKind.Outlook);

    bool EnsureClientId()
    {
        var id = ClientIdBox.Text.Trim();
        if (!Guid.TryParse(id, out _))
        {
            MessageBox.Show(this,
                "Bitte zuerst unten die Anwendungs-ID (Client-ID) Ihrer Microsoft-App-Registrierung eintragen.\n\n" +
                "Wie Sie diese erhalten, steht in der Anleitung (Abschnitt „Outlook-Konto“).",
                "Outlook-Konto", MessageBoxButton.OK, MessageBoxImage.Information);
            ClientIdBox.Focus();
            return false;
        }
        Storage.Settings.OutlookClientId = id; // wird für die Anmeldung sofort benötigt
        return true;
    }

    void Add(AccountKind kind)
    {
        if (kind == AccountKind.Outlook && !EnsureClientId()) return;
        var acc = new MailAccount { Kind = kind };
        var w = new AccountWindow(acc, true) { Owner = this };
        if (w.ShowDialog() == true)
        {
            _accounts.Add(acc);
            AccountList.SelectedItem = acc;
        }
    }

    void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (AccountList.SelectedItem is not MailAccount acc) return;
        if (acc.Kind == AccountKind.Outlook && !EnsureClientId()) return;
        var copy = acc.Clone();
        var w = new AccountWindow(copy, false) { Owner = this };
        if (w.ShowDialog() != true) return;
        var i = _accounts.IndexOf(acc);
        _accounts[i] = copy;
        AccountList.SelectedItem = copy;
    }

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (AccountList.SelectedItem is not MailAccount acc) return;
        if (MessageBox.Show(this, $"Konto „{acc.Title}“ aus WomMail entfernen?\n\nDie E-Mails auf dem Server bleiben erhalten.",
                "Konto entfernen", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _accounts.Remove(acc);
        _removed.Add(acc);
    }

    void OpenData_Click(object sender, RoutedEventArgs e) => Shell.OpenFolder(Storage.Dir);

    async void UpdateSuchen_Click(object sender, RoutedEventArgs e) => await Aktualisierung.SuchenAsync(this);

    void UpdateAuto_Click(object sender, RoutedEventArgs e)
    {
        var z = Aktualisierung.Zustand.Laden();
        z.Automatisch = UpdateAuto.IsChecked == true;
        z.Speichern();
    }

    async void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = Storage.Settings;
        s.Accounts = _accounts.ToList();
        s.OutlookClientId = ClientIdBox.Text.Trim();
        s.LoadRemoteImages = RemoteBox.IsChecked == true;
        s.RefreshMinutes = int.TryParse((RefreshBox.SelectedItem as ComboBoxItem)?.Tag as string, out var m) ? m : 5;
        s.VirusTotalKey = Secret.Protect(VtKeyBox.Password.Trim());
        try { Storage.SaveSettings(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Einstellungen konnten nicht gespeichert werden: " + ex.Message, "Fehler");
            return;
        }

        foreach (var r in _removed.Where(r => r.Kind == AccountKind.Outlook && s.Accounts.All(a => a.Id != r.Id)))
            await OutlookAuth.SignOutAsync(r);

        DialogResult = true;
    }
}
