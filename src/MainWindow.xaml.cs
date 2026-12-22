using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using MimeKit;
using WomMail.Models;
using WomMail.Services;
using WomMail.UI;

namespace WomMail;

public partial class MainWindow : Window
{
    readonly ObservableCollection<NavItem> _nav = new();
    readonly Dictionary<string, MailboxClient> _clients = new();
    readonly ObservableCollection<MailHeader> _messages = new();
    readonly ICollectionView _msgView;
    readonly TaskStore _tasks = new();
    readonly ListCollectionView _taskView;
    readonly DispatcherTimer _refreshTimer = new();
    readonly DispatcherTimer _taskRefreshTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };

    NavItem? _folderNav;
    TaskFilter _filter = TaskFilter.Today;
    MimeMessage? _msg;
    MailHeader? _msgHeader;
    int _loadVersion, _msgVersion;
    bool _suppressMsgSelect, _refreshing;
    bool _webReady, _webFailed, _allowRemoteOnce;
    string? _pendingHtml, _tempViewUri;

    static readonly (TaskFilter Filter, string Label, string Glyph)[] TaskFilters =
    {
        (TaskFilter.Today, "Heute", ""),
        (TaskFilter.Planned, "Geplant", ""),
        (TaskFilter.Important, "Wichtig", ""),
        (TaskFilter.All, "Alle Aufgaben", ""),
        (TaskFilter.Done, "Erledigt", ""),
    };

    static readonly Regex RemoteRx = new(@"(src|background)\s*=\s*[""']?\s*https?:|url\(\s*[""']?\s*https?:",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    MailboxClient? Client => _folderNav?.Account is { } a && _clients.TryGetValue(a.Id, out var c) ? c : null;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await Aktualisierung.BeimStartAsync(this);

        NavList.ItemsSource = _nav;
        _msgView = CollectionViewSource.GetDefaultView(_messages);
        _msgView.Filter = MessageFilter;
        MessageList.ItemsSource = _msgView;

        _taskView = new ListCollectionView(_tasks.Items) { Filter = TaskFilterFn, CustomSort = new TaskComparer() };
        TaskList.ItemsSource = _taskView;

        _tasks.Changed += prop =>
        {
            // Beim Tippen von Titel/Notizen die Liste nicht umsortieren
            if (prop is nameof(TaskItem.Title) or nameof(TaskItem.Notes) or nameof(TaskItem.DoneAt)) return;
            _taskRefreshTimer.Stop();
            _taskRefreshTimer.Start();
        };
        _taskRefreshTimer.Tick += (_, _) => { _taskRefreshTimer.Stop(); RefreshTasks(); };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast.Visibility = Visibility.Collapsed; };
        _refreshTimer.Tick += async (_, _) => await AutoRefreshAsync();

        Loaded += async (_, _) => await StartAsync();
        Closing += (_, _) =>
        {
            _tasks.SaveNow();
            foreach (var c in _clients.Values) c.Dispose();
        };
        PreviewKeyDown += Window_PreviewKeyDown;
    }

    // =====================================================================  Start & Seitenleiste

    async Task StartAsync()
    {
        _ = Task.Run(AttachmentSafety.CleanupTemp);
        _ = InitWebAsync();
        BuildNav();
        UpdateRefreshTimer();

        var inbox = _nav.FirstOrDefault(n => n.Kind == NavKind.Folder && n.Folder != null);
        if (inbox != null) NavList.SelectedItem = inbox;
        else NavList.SelectedItem = _nav.First(n => n.Kind == NavKind.TaskFilter && n.Filter == TaskFilter.Today);

        await LoadAllFoldersAsync();
    }

    Task LoadAllFoldersAsync() => Task.WhenAll(_clients.Values.ToList().Select(LoadFoldersAsync));

    static string GlyphOf(FolderRole r) => r switch
    {
        FolderRole.Inbox => "",
        FolderRole.Drafts => "",
        FolderRole.Sent => "",
        FolderRole.Archive => "",
        FolderRole.Junk => "",
        FolderRole.Trash => "",
        _ => ""
    };

    void BuildNav()
    {
        foreach (var c in _clients.Values) c.Dispose();
        _clients.Clear();
        _nav.Clear();
        _folderNav = null;

        _nav.Add(new NavItem { Kind = NavKind.Header, Label = "E-MAIL" });
        foreach (var a in Storage.Settings.Accounts)
        {
            _clients[a.Id] = new MailboxClient(a);
            _nav.Add(new NavItem { Kind = NavKind.Account, Label = a.Title, Account = a, Glyph = a.Kind == AccountKind.Outlook ? "" : "" });
            _nav.Add(new NavItem
            {
                Kind = NavKind.Folder, Label = "Posteingang", Account = a, Glyph = GlyphOf(FolderRole.Inbox),
                Folder = new FolderInfo("INBOX", "Posteingang", FolderRole.Inbox, 0)
            });
        }
        if (Storage.Settings.Accounts.Count == 0)
            _nav.Add(new NavItem { Kind = NavKind.Folder, Label = "Konto hinzufügen", Glyph = "" });

        _nav.Add(new NavItem { Kind = NavKind.Header, Label = "AUFGABEN" });
        foreach (var (f, label, glyph) in TaskFilters)
            _nav.Add(new NavItem { Kind = NavKind.TaskFilter, Filter = f, Label = label, Glyph = glyph });

        RefreshTaskCounts();
    }

    async Task LoadFoldersAsync(MailboxClient c)
    {
        try
        {
            var folders = await c.LoadFoldersAsync();
            var inboxNav = _nav.FirstOrDefault(n => n.Account == c.Account && n.Folder?.Role == FolderRole.Inbox);
            if (inboxNav == null) return; // Konto inzwischen entfernt

            foreach (var old in _nav.Where(n => n.Account == c.Account && n.Kind == NavKind.Folder && n != inboxNav).ToList())
                _nav.Remove(old);

            var idx = _nav.IndexOf(inboxNav);
            foreach (var f in folders.Where(f => f.Role != FolderRole.Inbox))
                _nav.Insert(++idx, new NavItem
                {
                    Kind = NavKind.Folder, Label = f.Name, Account = c.Account, Folder = f,
                    Glyph = GlyphOf(f.Role), Depth = f.Depth
                });

            await UpdateUnreadAsync(c);
        }
        catch (Exception ex)
        {
            ShowToast($"{c.Account.Title}: {MailboxClient.Friendly(ex)}", true);
        }
    }

    async Task UpdateUnreadAsync(MailboxClient c)
    {
        var inboxNav = _nav.FirstOrDefault(n => n.Account == c.Account && n.Folder?.Role == FolderRole.Inbox);
        if (inboxNav == null) return;
        try { inboxNav.Count = await c.GetUnreadAsync(inboxNav.Folder!.FullName); } catch { }
        UpdateTitle();
    }

    void UpdateTitle()
    {
        var total = _nav.Where(n => n.Folder?.Role == FolderRole.Inbox).Sum(n => n.Count);
        var name = "WomMail " + typeof(App).Assembly.GetName().Version?.ToString(3);
        Title = total > 0 ? $"{name} ({total} ungelesen)" : name;
    }

    void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NavList.SelectedItem is not NavItem n) return;

        if (n.Kind == NavKind.TaskFilter)
        {
            ShowTasks(n.Filter);
        }
        else if (n.Kind == NavKind.Folder)
        {
            if (n.Folder == null)
            {
                Dispatcher.BeginInvoke(() => { NavList.SelectedItem = null; OpenSettings(); });
                return;
            }
            _ = OpenFolderAsync(n);
        }
    }

    void UpdateRefreshTimer()
    {
        _refreshTimer.Stop();
        if (Storage.Settings.RefreshMinutes > 0)
        {
            _refreshTimer.Interval = TimeSpan.FromMinutes(Storage.Settings.RefreshMinutes);
            _refreshTimer.Start();
        }
    }

    async Task AutoRefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            RefreshTasks(); // "Heute" ändert sich um Mitternacht
            if (MailView.Visibility == Visibility.Visible && _folderNav != null)
                await OpenFolderAsync(_folderNav);
            foreach (var c in _clients.Values.ToList())
                await UpdateUnreadAsync(c);
        }
        finally { _refreshing = false; }
    }

    // =====================================================================  E-Mail-Liste

    async Task OpenFolderAsync(NavItem n)
    {
        MailView.Visibility = Visibility.Visible;
        TaskView.Visibility = Visibility.Collapsed;
        if (n.Folder == null || n.Account == null || !_clients.TryGetValue(n.Account.Id, out var client)) return;

        var sameFolder = _folderNav == n;
        _folderNav = n;
        FolderTitle.Text = n.Folder.Name;
        FolderSub.Text = n.Account.Title;
        EmptyAddAccount.Visibility = Visibility.Collapsed;

        var version = ++_loadVersion;
        var keepUid = sameFolder ? _msgHeader?.Uid : null;
        if (!sameFolder)
        {
            _messages.Clear();
            SearchBox.Text = "";
            ShowEmptyPane("Wählen Sie eine E-Mail aus, um sie zu lesen.");
        }
        ListBusy.Visibility = Visibility.Visible;
        ListInfo.Text = "";

        try
        {
            var list = await client.GetHeadersAsync(n.Folder);
            if (version != _loadVersion) return;

            _suppressMsgSelect = true;
            _messages.Clear();
            foreach (var h in list) _messages.Add(h);
            if (keepUid != null)
            {
                var again = _messages.FirstOrDefault(m => m.Uid == keepUid);
                MessageList.SelectedItem = again;
                if (again != null) _msgHeader = again;
            }
            _suppressMsgSelect = false;

            ListInfo.Text = list.Count == 0 ? "Dieser Ordner ist leer." : "";
            if (n.Folder.Role == FolderRole.Inbox && list.Count < 200)
            {
                n.Count = list.Count(m => !m.Seen);
                UpdateTitle();
            }
        }
        catch (Exception ex)
        {
            if (version == _loadVersion)
                ListInfo.Text = "Der Ordner konnte nicht geladen werden.\n\n" + MailboxClient.Friendly(ex);
        }
        finally
        {
            _suppressMsgSelect = false;
            if (version == _loadVersion) ListBusy.Visibility = Visibility.Collapsed;
        }
    }

    bool MessageFilter(object o)
    {
        var q = SearchBox?.Text?.Trim();
        if (string.IsNullOrEmpty(q)) return true;
        var h = (MailHeader)o;
        return h.Subject.Contains(q, StringComparison.CurrentCultureIgnoreCase)
               || h.Who.Contains(q, StringComparison.CurrentCultureIgnoreCase)
               || h.WhoAddress.Contains(q, StringComparison.CurrentCultureIgnoreCase);
    }

    void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => _msgView?.Refresh();

    async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_folderNav != null) await OpenFolderAsync(_folderNav);
        else await LoadAllFoldersAsync();
    }

    async void MessageList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressMsgSelect) return;
        if (MessageList.SelectedItem is not MailHeader h || _folderNav?.Folder is not { } folder || Client is not { } client)
            return;

        var v = ++_msgVersion;
        _allowRemoteOnce = false;
        _msgHeader = h;
        try
        {
            var msg = await client.GetMessageAsync(folder, h.Uid, markSeen: !h.Seen);
            if (v != _msgVersion) return;
            if (!h.Seen)
            {
                h.Seen = true;
                if (folder.Role == FolderRole.Inbox && _folderNav.Count > 0) _folderNav.Count--;
                UpdateTitle();
            }
            _msg = msg;
            ShowMessage(msg);
        }
        catch (Exception ex)
        {
            if (v == _msgVersion) ShowToast(MailboxClient.Friendly(ex), true);
        }
    }

    void MessageList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) { Delete_Click(sender, e); e.Handled = true; }
    }

    void ShowEmptyPane(string text)
    {
        _msg = null;
        _msgHeader = null;
        ReadPane.Visibility = Visibility.Collapsed;
        EmptyPane.Visibility = Visibility.Visible;
        EmptyText.Text = text;
    }

    // =====================================================================  E-Mail anzeigen

    void ShowMessage(MimeMessage m)
    {
        EmptyPane.Visibility = Visibility.Collapsed;
        ReadPane.Visibility = Visibility.Visible;

        ReadSubject.Text = string.IsNullOrWhiteSpace(m.Subject) ? "(kein Betreff)" : m.Subject;
        var from = m.From.Mailboxes.FirstOrDefault();
        ReadFrom.Text = from == null ? "(unbekannt)"
            : string.IsNullOrWhiteSpace(from.Name) ? from.Address : $"{from.Name} <{from.Address}>";
        ReadInitials.Text = Initials(string.IsNullOrWhiteSpace(from?.Name) ? from?.Address ?? "?" : from!.Name);

        static string Names(InternetAddressList l) =>
            string.Join(", ", l.Mailboxes.Select(x => string.IsNullOrWhiteSpace(x.Name) ? x.Address : x.Name));
        var to = Names(m.To);
        var cc = Names(m.Cc);
        ReadTo.Text = "An: " + to + (cc.Length > 0 ? "    Cc: " + cc : "");
        ReadTo.ToolTip = ReadTo.Text;
        ReadDate.Text = m.Date.LocalDateTime.ToString("ddd, dd.MM.yyyy  HH:mm");
        ReadToggleBtn.Content = _msgHeader?.Seen == false ? "Gelesen" : "Ungelesen";

        AttachmentList.ItemsSource = m.Attachments.Select(AttachmentEntry.FromEntity).ToList();
        RenderBody(m);
    }

    static string Initials(string name)
    {
        var parts = name.Split(new[] { ' ', '.', '@', '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "?";
        var s = parts.Length == 1 ? parts[0][..1] : parts[0][..1] + parts[^1][..1];
        return s.ToUpperInvariant();
    }

    static string BodyText(MimeMessage m)
    {
        if (m.TextBody != null) return m.TextBody;
        if (m.HtmlBody != null) return TextUtil.HtmlToText(m.HtmlBody);
        return "";
    }

    void RenderBody(MimeMessage m)
    {
        if (_webFailed || !_webReady)
        {
            PlainBody.Text = BodyText(m);
            if (_webFailed) return;
        }

        var body = BodyHtml(m);
        var allowRemote = Storage.Settings.LoadRemoteImages || _allowRemoteOnce;
        RemoteBanner.Visibility = !allowRemote && RemoteRx.IsMatch(body) ? Visibility.Visible : Visibility.Collapsed;

        var doc = WrapHtml(body, allowRemote);
        if (_webReady) NavigateHtml(doc);
        else _pendingHtml = doc;
    }

    static string BodyHtml(MimeMessage m)
    {
        if (m.HtmlBody != null) return InlineCid(m, m.HtmlBody);
        var enc = WebUtility.HtmlEncode(m.TextBody ?? "");
        enc = Regex.Replace(enc, @"(https?://[^\s<>""]+)", "<a href=\"$1\">$1</a>");
        return "<div style='white-space:pre-wrap'>" + enc + "</div>";
    }

    // =====================================================================  Als PDF speichern

    bool _pdfBusy;

    async void SavePdf_Click(object sender, RoutedEventArgs e) => await SavePdfAsync();

    async Task SavePdfAsync()
    {
        if (_msg is not { } m || _pdfBusy) return;
        if (!_webReady)
        {
            ShowToast(_webFailed
                ? "Für den PDF-Export wird die Windows-Komponente „Microsoft Edge WebView2“ benötigt."
                : "Die Ansicht wird noch vorbereitet – bitte gleich noch einmal versuchen.", true);
            return;
        }

        var s = Storage.Settings;
        var atts = m.Attachments.Select(AttachmentEntry.FromEntity).ToList();
        var mode = PdfAttachmentMode.None;
        var openAfter = s.OpenPdfAfterSave;
        if (atts.Count > 0)
        {
            var dlg = new PdfExportWindow(m.Subject, atts, s.PdfAttachments, s.OpenPdfAfterSave) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            mode = dlg.Mode;
            openAfter = dlg.OpenAfterSave;
            s.PdfAttachments = mode;
        }

        var folder = Directory.Exists(s.LastPdfFolder) ? s.LastPdfFolder
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var save = new SaveFileDialog
        {
            Title = "E-Mail als PDF speichern",
            FileName = PdfExport.DefaultFileName(m),
            InitialDirectory = folder,
            Filter = "PDF-Dokument (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true
        };
        if (save.ShowDialog(this) != true) return;
        var pdfPath = save.FileName;
        var attFolder = PdfExport.AttachmentFolderFor(pdfPath);

        s.LastPdfFolder = Path.GetDirectoryName(pdfPath);
        s.OpenPdfAfterSave = openAfter;
        try { Storage.SaveSettings(); } catch { }

        _pdfBusy = true;
        ListBusy.Visibility = Visibility.Visible;
        var tmp = Path.Combine(Storage.LocalDir, $"export-{Guid.NewGuid():N}.pdf");
        try
        {
            Directory.CreateDirectory(Storage.LocalDir);
            var allowRemote = s.LoadRemoteImages || _allowRemoteOnce;
            var header = PdfExport.Header(m, atts, mode, Path.GetFileName(attFolder));
            var ok = await PrintHtmlToPdfAsync(WrapHtml(header + BodyHtml(m), allowRemote), tmp);
            if (!ok || !File.Exists(tmp)) throw new IOException("Die PDF konnte nicht erzeugt werden.");

            var title = string.IsNullOrWhiteSpace(m.Subject) ? null : m.Subject;
            var note = "";
            switch (mode)
            {
                case PdfAttachmentMode.Embed:
                    try
                    {
                        await Task.Run(() => PdfExport.Embed(tmp, pdfPath, atts, title));
                    }
                    catch
                    {
                        // Notlösung: PDF ohne eingebettete Anhänge, Anhänge daneben ablegen
                        File.Copy(tmp, pdfPath, true);
                        await Task.Run(() => PdfExport.SaveSeparately(attFolder, atts));
                        note = " Die Anhänge konnten nicht eingebettet werden und liegen im Ordner daneben.";
                    }
                    break;
                case PdfAttachmentMode.Separate:
                    File.Copy(tmp, pdfPath, true);
                    await Task.Run(() => PdfExport.SaveSeparately(attFolder, atts));
                    note = $" Anhänge im Ordner „{Path.GetFileName(attFolder)}“.";
                    break;
                default:
                    await Task.Run(() => PdfExport.Embed(tmp, pdfPath, Array.Empty<AttachmentEntry>(), title));
                    break;
            }

            ShowToast($"PDF gespeichert: {Path.GetFileName(pdfPath)}.{note}", false, "");
            if (openAfter) Shell.OpenFile(pdfPath);
        }
        catch (Exception ex)
        {
            ShowToast("PDF konnte nicht gespeichert werden: " + ex.Message, true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            _pdfBusy = false;
            ListBusy.Visibility = Visibility.Collapsed;
            if (_msg != null) RenderBody(_msg); // normale Ansicht wiederherstellen
        }
    }

    /// <summary>Lädt das HTML in die Ansicht und druckt es mit Edge in eine PDF (A4).</summary>
    async Task<bool> PrintHtmlToPdfAsync(string html, string path)
    {
        var core = Web.CoreWebView2;
        var loaded = new TaskCompletionSource<bool>();
        void Done(object? _, CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult(e.IsSuccess);
        core.NavigationCompleted += Done;
        try
        {
            NavigateHtml(html);
            if (await Task.WhenAny(loaded.Task, Task.Delay(20000)) != loaded.Task || !loaded.Task.Result) return false;
            await Task.Delay(150); // Bilder fertig zeichnen lassen

            var ps = core.Environment.CreatePrintSettings();
            ps.Orientation = CoreWebView2PrintOrientation.Portrait;
            ps.PageWidth = 8.27;   // A4 in Zoll
            ps.PageHeight = 11.69;
            ps.MarginTop = ps.MarginBottom = 0.55;
            ps.MarginLeft = ps.MarginRight = 0.55;
            ps.ShouldPrintBackgrounds = true;
            ps.ShouldPrintHeaderAndFooter = false;
            return await core.PrintToPdfAsync(path, ps);
        }
        finally { core.NavigationCompleted -= Done; }
    }

    static string WrapHtml(string body, bool remote)
    {
        var csp = remote
            ? "default-src 'none'; img-src data: https: http:; style-src 'unsafe-inline' https: http:; font-src data: https:"
            : "default-src 'none'; img-src data:; style-src 'unsafe-inline'; font-src data:";
        return "<!DOCTYPE html><html><head><meta charset=\"utf-8\">" +
               $"<meta http-equiv=\"Content-Security-Policy\" content=\"{csp}\">" +
               "<base target=\"_blank\">" +
               "<style>html,body{margin:0;padding:0;background:#fff}" +
               "body{padding:20px 28px;font-family:'Segoe UI',sans-serif;font-size:14px;line-height:1.5;color:#0B1B2E;overflow-wrap:anywhere}" +
               "img{max-width:100%;height:auto}a{color:#138A9C}" +
               "blockquote{border-left:3px solid #1FB5C9;margin:8px 0;padding-left:12px;color:#5B6B7D}</style>" +
               "</head><body>" + body + "</body></html>";
    }

    static string InlineCid(MimeMessage m, string html)
    {
        foreach (var part in m.BodyParts.OfType<MimePart>())
        {
            if (string.IsNullOrEmpty(part.ContentId) || part.Content == null) continue;
            if (!html.Contains("cid:" + part.ContentId, StringComparison.OrdinalIgnoreCase)) continue;
            using var ms = new MemoryStream();
            part.Content.DecodeTo(ms);
            var uri = $"data:{part.ContentType.MimeType};base64,{Convert.ToBase64String(ms.ToArray())}";
            html = Regex.Replace(html, "cid:" + Regex.Escape(part.ContentId), uri, RegexOptions.IgnoreCase);
        }
        return html;
    }

    async Task InitWebAsync()
    {
        try
        {
            Directory.CreateDirectory(Storage.LocalDir);
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Storage.LocalDir, "WebView2"));
            await Web.EnsureCoreWebView2Async(env);
            var s = Web.CoreWebView2.Settings;
            s.IsScriptEnabled = false;
            s.AreDevToolsEnabled = false;
            s.IsWebMessageEnabled = false;
            s.AreHostObjectsAllowed = false;
            s.IsPasswordAutosaveEnabled = false;
            s.IsGeneralAutofillEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false;
            s.IsStatusBarEnabled = true;

            // Links nie im Lesebereich öffnen, sondern im Standardbrowser bzw. als neue E-Mail
            Web.CoreWebView2.NavigationStarting += (_, e) =>
            {
                if (e.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                    e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
                    e.Uri == _tempViewUri) return;
                e.Cancel = true;
                if (e.IsUserInitiated) OpenLink(e.Uri); // nur auf Klick, nie durch die E-Mail selbst
            };
            Web.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                OpenLink(e.Uri);
            };

            _webReady = true;
            PlainBody.Visibility = Visibility.Collapsed;
            if (_pendingHtml != null) { NavigateHtml(_pendingHtml); _pendingHtml = null; }
        }
        catch
        {
            // WebView2-Laufzeit fehlt -> Text-Ansicht
            _webFailed = true;
            Web.Visibility = Visibility.Collapsed;
            PlainBody.Visibility = Visibility.Visible;
            if (_msg != null) PlainBody.Text = BodyText(_msg);
        }
    }

    void NavigateHtml(string doc)
    {
        if (doc.Length < 1_500_000)
        {
            Web.NavigateToString(doc);
            return;
        }
        // Sehr große E-Mails über eine temporäre Datei anzeigen
        Directory.CreateDirectory(Storage.LocalDir);
        var file = Path.Combine(Storage.LocalDir, "ansicht.html");
        File.WriteAllText(file, doc);
        _tempViewUri = new Uri(file).AbsoluteUri;
        Web.CoreWebView2.Navigate(_tempViewUri);
    }

    void OpenLink(string uri)
    {
        if (uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            var addr = WebUtility.UrlDecode(uri[7..].Split('?')[0]);
            Dispatcher.BeginInvoke(() => OpenCompose(ComposeMode.New, null, addr));
            return;
        }
        Shell.OpenUrl(uri);
    }

    void LoadImages_Click(object sender, RoutedEventArgs e)
    {
        _allowRemoteOnce = true;
        if (_msg != null) RenderBody(_msg);
    }

    void Attachment_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not AttachmentEntry a) return;
        // Jeder Anhang wird vor dem Öffnen/Speichern geprüft (Defender lokal + VirusTotal per Fingerabdruck)
        var w = new AttachmentScanWindow(a) { Owner = this };
        w.Saved += file => ShowToast($"Gespeichert: {Path.GetFileName(file)}");
        w.ShowDialog();
    }

    // =====================================================================  E-Mail-Aktionen

    void OpenCompose(ComposeMode mode, MimeMessage? original, string? to = null)
    {
        if (_clients.Count == 0)
        {
            ShowToast("Bitte zuerst ein E-Mail-Konto einrichten.", true);
            OpenSettings();
            return;
        }
        var w = new ComposeWindow(_clients.Values.ToList(), Client, mode, original, to, OnSent) { Owner = this };
        w.Show();
    }

    void OnSent(MailboxClient client)
    {
        ShowToast("E-Mail wurde gesendet.");
        if (_folderNav?.Folder?.Role == FolderRole.Sent && _folderNav.Account == client.Account)
            _ = OpenFolderAsync(_folderNav);
    }

    void NewMail_Click(object sender, RoutedEventArgs e) => OpenCompose(ComposeMode.New, null);
    void Reply_Click(object sender, RoutedEventArgs e) { if (_msg != null) OpenCompose(ComposeMode.Reply, _msg); }
    void ReplyAll_Click(object sender, RoutedEventArgs e) { if (_msg != null) OpenCompose(ComposeMode.ReplyAll, _msg); }
    void Forward_Click(object sender, RoutedEventArgs e) { if (_msg != null) OpenCompose(ComposeMode.Forward, _msg); }

    void MailToTask_Click(object sender, RoutedEventArgs e)
    {
        if (_msg == null) return;
        var from = _msg.From.Mailboxes.FirstOrDefault();
        var who = from == null ? "" : string.IsNullOrWhiteSpace(from.Name) ? from.Address : from.Name;
        var text = BodyText(_msg).Trim();
        if (text.Length > 1500) text = text[..1500] + " …";

        var task = new TaskItem
        {
            Title = string.IsNullOrWhiteSpace(_msg.Subject) ? $"E-Mail von {who}" : _msg.Subject,
            Notes = text,
            Source = $"Aus E-Mail von {who} vom {_msg.Date.LocalDateTime:dd.MM.yyyy HH:mm}",
        };
        _tasks.Items.Add(task);
        RefreshTasks();
        ShowToast("Aufgabe angelegt – zu finden unter „Alle Aufgaben“.", false, "");
    }

    async void ToggleRead_Click(object sender, RoutedEventArgs e)
    {
        if (_msgHeader is not { } h || _folderNav?.Folder is not { } folder || Client is not { } client) return;
        var seen = !h.Seen;
        try
        {
            await client.SetSeenAsync(folder, h.Uid, seen);
            h.Seen = seen;
            ReadToggleBtn.Content = seen ? "Ungelesen" : "Gelesen";
            if (folder.Role == FolderRole.Inbox) { _folderNav.Count = Math.Max(0, _folderNav.Count + (seen ? -1 : 1)); UpdateTitle(); }
        }
        catch (Exception ex) { ShowToast(MailboxClient.Friendly(ex), true); }
    }

    async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_msgHeader is not { } h || _folderNav?.Folder is not { } folder || Client is not { } client) return;
        if (folder.Role == FolderRole.Trash || client.FolderOf(FolderRole.Trash) == null)
        {
            if (MessageBox.Show(this, "Diese E-Mail endgültig löschen?", "Löschen",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        }
        try
        {
            await client.DeleteAsync(folder, h.Uid);
            var idx = MessageList.SelectedIndex;
            _messages.Remove(h);
            if (!h.Seen && folder.Role == FolderRole.Inbox && _folderNav.Count > 0) { _folderNav.Count--; UpdateTitle(); }
            ShowEmptyPane("Wählen Sie eine E-Mail aus, um sie zu lesen.");
            if (MessageList.Items.Count > 0)
            {
                MessageList.SelectedIndex = Math.Min(Math.Max(idx, 0), MessageList.Items.Count - 1);
                (MessageList.ItemContainerGenerator.ContainerFromIndex(MessageList.SelectedIndex) as ListBoxItem)?.Focus();
            }
        }
        catch (Exception ex) { ShowToast(MailboxClient.Friendly(ex), true); }
    }

    // =====================================================================  Aufgaben

    void ShowTasks(TaskFilter f)
    {
        _filter = f;
        MailView.Visibility = Visibility.Collapsed;
        TaskView.Visibility = Visibility.Visible;
        var info = TaskFilters.First(x => x.Filter == f);
        TaskTitle.Text = info.Label;
        TaskIcon.Text = info.Glyph;
        AddBar.Visibility = f == TaskFilter.Done ? Visibility.Collapsed : Visibility.Visible;
        TaskList.SelectedItem = null;
        RefreshTasks();
    }

    bool TaskFilterFn(object o)
    {
        var t = (TaskItem)o;
        return _filter switch
        {
            TaskFilter.Today => !t.Done && t.Due.HasValue && t.Due.Value <= DateTime.Today,
            TaskFilter.Planned => !t.Done && t.Due.HasValue,
            TaskFilter.Important => !t.Done && t.Important,
            TaskFilter.All => !t.Done,
            TaskFilter.Done => t.Done,
            _ => true
        };
    }

    void RefreshTasks()
    {
        _taskView.Refresh();
        var n = _taskView.Count;
        TaskEmpty.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        TaskEmptyText.Text = _filter switch
        {
            TaskFilter.Today => "Für heute ist nichts geplant.",
            TaskFilter.Done => "Noch keine Aufgaben erledigt.",
            _ => "Keine offenen Aufgaben."
        };
        TaskSub.Text = _filter switch
        {
            TaskFilter.Today => DateTime.Today.ToString("dddd, d. MMMM yyyy") + (n > 0 ? $"  ·  {n} offen" : ""),
            TaskFilter.Done => n == 1 ? "1 erledigte Aufgabe" : $"{n} erledigte Aufgaben",
            _ => n == 1 ? "1 offene Aufgabe" : $"{n} offene Aufgaben"
        };
        RefreshTaskCounts();
    }

    void RefreshTaskCounts()
    {
        foreach (var item in _nav.Where(x => x.Kind == NavKind.TaskFilter))
        {
            item.Count = item.Filter switch
            {
                TaskFilter.Today => _tasks.Items.Count(t => !t.Done && t.Due.HasValue && t.Due.Value <= DateTime.Today),
                TaskFilter.Important => _tasks.Items.Count(t => !t.Done && t.Important),
                TaskFilter.All => _tasks.Items.Count(t => !t.Done),
                _ => 0
            };
        }
    }

    void AddTask()
    {
        var title = NewTaskBox.Text.Trim();
        if (title.Length == 0) return;
        var t = new TaskItem
        {
            Title = title,
            Due = _filter is TaskFilter.Today or TaskFilter.Planned ? DateTime.Today : null,
            Important = _filter == TaskFilter.Important,
        };
        _tasks.Items.Add(t);
        NewTaskBox.Text = "";
        RefreshTasks();
    }

    void NewTaskBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { AddTask(); e.Handled = true; }
    }

    void AddTask_Click(object sender, RoutedEventArgs e) { AddTask(); NewTaskBox.Focus(); }

    void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TaskList.SelectedItem is TaskItem t)
        {
            TaskDetail.DataContext = t;
            TaskCreated.Text = $"Erstellt am {t.Created:dd.MM.yyyy, HH:mm} Uhr" +
                               (t.DoneAt is { } d ? $"  ·  erledigt am {d:dd.MM.yyyy}" : "");
            TaskDetail.Visibility = Visibility.Visible;
        }
        else
        {
            TaskDetail.Visibility = Visibility.Collapsed;
            TaskDetail.DataContext = null;
        }
    }

    void TaskList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) { DeleteTask_Click(sender, e); e.Handled = true; }
    }

    TaskItem? CurrentTask => TaskDetail.DataContext as TaskItem;

    void DueToday_Click(object sender, RoutedEventArgs e) { if (CurrentTask is { } t) t.Due = DateTime.Today; }
    void DueTomorrow_Click(object sender, RoutedEventArgs e) { if (CurrentTask is { } t) t.Due = DateTime.Today.AddDays(1); }
    void DueNextWeek_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTask is not { } t) return;
        var days = ((int)DayOfWeek.Monday - (int)DateTime.Today.DayOfWeek + 7) % 7;
        t.Due = DateTime.Today.AddDays(days == 0 ? 7 : days);
    }
    void DueNone_Click(object sender, RoutedEventArgs e) { if (CurrentTask is { } t) t.Due = null; }

    void DeleteTask_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTask is not { } t) return;
        if (MessageBox.Show(this, $"Aufgabe „{t.Title}“ löschen?", "Aufgabe löschen",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _tasks.Items.Remove(t);
        RefreshTasks();
    }

    void CloseTask_Click(object sender, RoutedEventArgs e) => TaskList.SelectedItem = null;

    // =====================================================================  Einstellungen, Tastatur, Hinweise

    void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    async void OpenSettings()
    {
        var w = new SettingsWindow { Owner = this };
        if (w.ShowDialog() != true) return;

        UpdateRefreshTimer();
        BuildNav();
        var inbox = _nav.FirstOrDefault(n => n.Kind == NavKind.Folder && n.Folder != null);
        if (inbox != null) NavList.SelectedItem = inbox;
        else NavList.SelectedItem = _nav.First(n => n.Kind == NavKind.TaskFilter);
        await LoadAllFoldersAsync();
    }

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (e.Key == Key.F5) { Refresh_Click(sender, e); e.Handled = true; }
        else if (ctrl && e.Key == Key.N) { OpenCompose(ComposeMode.New, null); e.Handled = true; }
        else if (ctrl && e.Key == Key.R && _msg != null && MailView.Visibility == Visibility.Visible) { OpenCompose(ComposeMode.Reply, _msg); e.Handled = true; }
        else if (ctrl && e.Key == Key.P && _msg != null && MailView.Visibility == Visibility.Visible) { _ = SavePdfAsync(); e.Handled = true; }
        else if (ctrl && e.Key == Key.T && TaskView.Visibility == Visibility.Visible) { NewTaskBox.Focus(); e.Handled = true; }
    }

    void ShowToast(string text, bool error = false, string? glyph = null)
    {
        ToastText.Text = text;
        ToastIcon.Text = glyph ?? (error ? "" : "");
        ToastIcon.Foreground = error ? (System.Windows.Media.Brush)FindResource("Danger") : (System.Windows.Media.Brush)FindResource("Accent");
        Toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(error ? 7 : 4);
        _toastTimer.Start();
    }
}
