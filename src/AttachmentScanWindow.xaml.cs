using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using WomMail.Services;
using WomMail.UI;

namespace WomMail;

/// <summary>
/// Prüft einen Anhang mit Microsoft Defender (lokal) und VirusTotal (nur Fingerabdruck),
/// bevor er geöffnet oder gespeichert werden kann.
/// </summary>
public partial class AttachmentScanWindow : Window
{
    static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x2E, 0x9E, 0x5B));
    static readonly Brush GreenSoft = new SolidColorBrush(Color.FromRgb(0xE6, 0xF5, 0xEC));
    static readonly Brush Yellow = new SolidColorBrush(Color.FromRgb(0xDE, 0x96, 0x00));
    static readonly Brush YellowSoft = new SolidColorBrush(Color.FromRgb(0xFF, 0xF6, 0xE2));
    static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xC8, 0x36, 0x4A));
    static readonly Brush RedSoft = new SolidColorBrush(Color.FromRgb(0xFD, 0xEE, 0xEE));

    readonly AttachmentEntry _att;
    readonly bool _dangerousType;
    byte[] _data = Array.Empty<byte>();
    string _sha = "";
    string? _tempPath;
    bool _opened;
    ScanResult _def = new(ScanVerdict.Unavailable, "");
    ScanResult _vt = new(ScanVerdict.Unavailable, "");

    public AttachmentScanWindow(AttachmentEntry att)
    {
        InitializeComponent();
        _att = att;
        _dangerousType = AttachmentSafety.IsDangerousType(att.Name);
        FileText.Text = att.Label;
        TypeRow.Visibility = _dangerousType ? Visibility.Visible : Visibility.Collapsed;
        TypeTitle.Text = $"Dateityp „{Path.GetExtension(att.Name).ToLowerInvariant()}“";

        Loaded += async (_, _) => await CheckAsync();
        Closed += (_, _) =>
        {
            // Nicht geöffnete Prüfkopie sofort entfernen
            if (!_opened && _tempPath != null)
                try { Directory.Delete(Path.GetDirectoryName(_tempPath)!, true); } catch { }
        };
    }

    async Task CheckAsync()
    {
        try
        {
            using (var ms = new MemoryStream())
            {
                _att.WriteTo(ms);
                _data = ms.ToArray();
            }
            _sha = AttachmentSafety.Sha256(_data);

            var vtTask = VirusTotal.LookupAsync(_sha);
            Task<ScanResult> defTask;
            try
            {
                _tempPath = await Task.Run(() => AttachmentSafety.WriteTemp(_data, _att.Name));
                defTask = DefenderScan.ScanAsync(_tempPath);
            }
            catch (Exception ex) when (AttachmentSafety.IsVirusBlocked(ex))
            {
                _tempPath = null;
                defTask = Task.FromResult(new ScanResult(ScanVerdict.Malicious, "Schadsoftware erkannt – Windows hat das Speichern blockiert."));
            }

            _vt = await vtTask;
            SetRow(VtIcon, VtText, _vt);
            _def = await defTask;
            SetRow(DefIcon, DefText, _def);
        }
        catch (Exception ex)
        {
            _def = new(ScanVerdict.Error, "Prüfung nicht möglich: " + ex.Message);
            SetRow(DefIcon, DefText, _def);
        }
        Evaluate();
    }

    static void SetRow(TextBlock icon, TextBlock text, ScanResult r)
    {
        text.Text = r.Text;
        (icon.Text, icon.Foreground) = r.Verdict switch
        {
            ScanVerdict.Clean => ("", Green),
            ScanVerdict.Malicious or ScanVerdict.Suspicious => ("", Red),
            ScanVerdict.Unknown => ("", Yellow),
            ScanVerdict.Error => ("", Yellow),
            _ => ("", (Brush)Application.Current.FindResource("Steel"))
        };
    }

    void SetBanner(string glyph, Brush color, Brush background, string title, string text)
    {
        BannerIcon.Text = glyph;
        BannerIcon.Foreground = color;
        Banner.Background = background;
        Banner.BorderBrush = color;
        BannerTitle.Text = title;
        BannerText.Text = text;
    }

    bool IsThreat => _def.IsThreat || _vt.IsThreat;

    void Evaluate()
    {
        Busy.Visibility = Visibility.Collapsed;
        SaveBtn.IsEnabled = _data.Length > 0;
        ReportBtn.Visibility = _vt.Link != null ? Visibility.Visible : Visibility.Collapsed;
        UploadBtn.Visibility = _vt.Verdict == ScanVerdict.Unknown && VirusTotal.Configured && !IsThreat
            ? Visibility.Visible : Visibility.Collapsed;
        OpenBtn.IsEnabled = !IsThreat && !_dangerousType && _data.Length > 0;

        if (IsThreat)
        {
            SetBanner("", Red, RedSoft, "Achtung – gefährlicher Anhang!",
                "Dieser Anhang enthält sehr wahrscheinlich Schadsoftware. Bitte nicht öffnen und die E-Mail am besten löschen.");
        }
        else if (_dangerousType)
        {
            SetBanner("", Yellow, YellowSoft, "Vorsicht – Programmdatei",
                "Es wurde nichts gefunden, aber dieser Dateityp kann Programme starten. Nur speichern, wenn Sie den Absender kennen und genau diesen Anhang erwartet haben.");
        }
        else if (_vt.Verdict == ScanVerdict.Clean)
        {
            SetBanner("", Green, GreenSoft, "Keine Gefahr gefunden",
                "Der Anhang ist unauffällig und kann geöffnet werden.");
        }
        else if (_def.Verdict == ScanVerdict.Clean)
        {
            var why = _vt.Verdict switch
            {
                ScanVerdict.Unknown => "VirusTotal kennt diese Datei noch nicht – bei persönlichen Dokumenten (Rechnungen, Briefe) ist das normal.",
                ScanVerdict.Unavailable => "VirusTotal ist nicht eingerichtet.",
                _ => _vt.Text
            };
            SetBanner("", Green, GreenSoft, "Microsoft Defender hat nichts gefunden",
                why + " Öffnen Sie den Anhang nur, wenn Sie ihn vom Absender erwartet haben.");
        }
        else
        {
            SetBanner("", Yellow, YellowSoft, "Nicht vollständig geprüft",
                "Der Anhang konnte nicht sicher geprüft werden. Öffnen Sie ihn nur, wenn Sie den Absender kennen und den Anhang erwartet haben.");
        }
    }

    void Open_Click(object sender, RoutedEventArgs e)
    {
        var fullyChecked = _def.Verdict == ScanVerdict.Clean || _vt.Verdict == ScanVerdict.Clean;
        if (!fullyChecked && MessageBox.Show(this, $"„{_att.Name}“ konnte nicht geprüft werden.\n\nTrotzdem öffnen?", "Anhang öffnen",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        try
        {
            if (_tempPath == null || !File.Exists(_tempPath)) _tempPath = AttachmentSafety.WriteTemp(_data, _att.Name);
            _opened = true;
            Shell.OpenFile(_tempPath);
            Close();
        }
        catch (Exception ex) when (AttachmentSafety.IsVirusBlocked(ex))
        {
            _def = new(ScanVerdict.Malicious, "Schadsoftware erkannt – Windows hat das Öffnen blockiert.");
            SetRow(DefIcon, DefText, _def);
            Evaluate();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Der Anhang konnte nicht geöffnet werden: " + ex.Message, "Anhang öffnen");
        }
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        if ((IsThreat || _dangerousType) && MessageBox.Show(this,
                IsThreat
                    ? "Dieser Anhang ist sehr wahrscheinlich gefährlich.\n\nWirklich speichern?"
                    : "Dieser Dateityp kann Programme starten.\n\nWirklich speichern?",
                "Anhang speichern", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        var dlg = new SaveFileDialog { FileName = _att.Name, Title = "Anhang speichern" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllBytes(dlg.FileName, _data);
            AttachmentSafety.MarkFromInternet(dlg.FileName);
            Saved?.Invoke(dlg.FileName);
            Close();
        }
        catch (Exception ex) when (AttachmentSafety.IsVirusBlocked(ex))
        {
            MessageBox.Show(this, "Windows hat das Speichern blockiert, weil die Datei Schadsoftware enthält.", "Anhang speichern",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Der Anhang konnte nicht gespeichert werden: " + ex.Message, "Anhang speichern");
        }
    }

    /// <summary>Wird nach erfolgreichem Speichern mit dem Dateipfad aufgerufen.</summary>
    public event Action<string>? Saved;

    async void Upload_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this,
                $"„{_att.Name}“ wird an VirusTotal übertragen.\n\n" +
                "Hochgeladene Dateien sind danach für Sicherheitsfirmen weltweit einsehbar. " +
                "Laden Sie keine persönlichen Dokumente hoch (Rechnungen, Verträge, Ausweise, Arztbriefe …).\n\n" +
                "Trotzdem hochladen?",
                "Bei VirusTotal hochladen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        UploadBtn.IsEnabled = OpenBtn.IsEnabled = SaveBtn.IsEnabled = false;
        Busy.Visibility = Visibility.Visible;
        VtIcon.Text = "";
        VtIcon.Foreground = (Brush)FindResource("Accent");
        var progress = new Progress<string>(t => VtText.Text = t);
        _vt = await VirusTotal.UploadAsync(_data, _att.Name, _sha, progress);
        SetRow(VtIcon, VtText, _vt);
        UploadBtn.IsEnabled = true;
        Evaluate();
    }

    void Report_Click(object sender, RoutedEventArgs e)
    {
        if (_vt.Link != null) Shell.OpenUrl(_vt.Link);
    }
}
