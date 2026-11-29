using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using MimeKit;
using WomMail.Models;
using WomMail.Services;
using WomMail.UI;

namespace WomMail;

public enum ComposeMode { New, Reply, ReplyAll, Forward }

public partial class ComposeWindow : Window
{
    readonly IReadOnlyList<MailboxClient> _clients;
    readonly ComposeMode _mode;
    readonly MimeMessage? _original;
    readonly Action<MailboxClient>? _onSent;
    readonly ObservableCollection<AttachmentEntry> _attachments = new();
    string _initialBody = "";
    bool _sent, _sending;

    public ComposeWindow(IReadOnlyList<MailboxClient> clients, MailboxClient? preferred, ComposeMode mode,
                         MimeMessage? original, string? to, Action<MailboxClient>? onSent)
    {
        InitializeComponent();
        _clients = clients;
        _mode = mode;
        _original = original;
        _onSent = onSent;

        FromBox.ItemsSource = clients.Select(c => c.Account).ToList();
        FromBox.SelectedItem = (preferred ?? clients[0]).Account;
        AttachList.ItemsSource = _attachments;

        Prefill(to);
        _initialBody = BodyBox.Text;

        Loaded += (_, _) =>
        {
            if (mode is ComposeMode.Reply or ComposeMode.ReplyAll) { BodyBox.Focus(); BodyBox.CaretIndex = 0; }
            else ToBox.Focus();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { Send_Click(this, e); e.Handled = true; }
        };
        Closing += OnClosing;
    }

    MailAccount Account => (MailAccount)FromBox.SelectedItem;

    string SignatureBlock => string.IsNullOrWhiteSpace(Account.Signature) ? "" : "\n\n-- \n" + Account.Signature.Trim();

    static string BodyText(MimeMessage m)
    {
        if (m.TextBody != null) return m.TextBody;
        if (m.HtmlBody != null) return TextUtil.HtmlToText(m.HtmlBody);
        return "";
    }

    static string Prefixed(string? subject, string prefix, params string[] known)
    {
        var s = (subject ?? "").Trim();
        foreach (var k in known.Append(prefix))
            if (s.StartsWith(k, StringComparison.OrdinalIgnoreCase)) return s;
        return prefix + " " + s;
    }

    static string Format(InternetAddressList l) => string.Join(", ", l.Mailboxes.Select(m => m.ToString()));

    void Prefill(string? to)
    {
        var m = _original;
        if (m == null || _mode == ComposeMode.New)
        {
            Title = "Neue E-Mail";
            ToBox.Text = to ?? "";
            BodyBox.Text = SignatureBlock.Length > 0 ? "\n" + SignatureBlock : "";
            return;
        }

        var from = m.From.Mailboxes.FirstOrDefault();
        var header =
            "-------- Ursprüngliche Nachricht --------\n" +
            $"Von: {from}\n" +
            $"Gesendet: {m.Date.LocalDateTime:dddd, dd. MMMM yyyy HH:mm}\n" +
            $"An: {Format(m.To)}\n" +
            (m.Cc.Count > 0 ? $"Cc: {Format(m.Cc)}\n" : "") +
            $"Betreff: {m.Subject}\n\n";

        if (_mode == ComposeMode.Forward)
        {
            Title = "Weiterleiten";
            SubjectBox.Text = Prefixed(m.Subject, "WG:", "Fwd:", "FW:");
            BodyBox.Text = "\n" + SignatureBlock + "\n\n" + header + BodyText(m);
            foreach (var a in m.Attachments) _attachments.Add(AttachmentEntry.FromEntity(a));
            return;
        }

        Title = _mode == ComposeMode.ReplyAll ? "Allen antworten" : "Antworten";
        SubjectBox.Text = Prefixed(m.Subject, "AW:", "Re:", "Aw:");

        var replyTo = m.ReplyTo.Count > 0 ? m.ReplyTo : m.From;
        var toList = new InternetAddressList(replyTo.Mailboxes);
        if (_mode == ComposeMode.ReplyAll)
        {
            var own = new HashSet<string>(_clients.Select(c => c.Account.Email), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(toList.Mailboxes.Select(x => x.Address), StringComparer.OrdinalIgnoreCase);
            foreach (var x in m.To.Mailboxes.Where(x => !own.Contains(x.Address) && seen.Add(x.Address))) toList.Add(x);
            CcBox.Text = string.Join(", ", m.Cc.Mailboxes.Where(x => !own.Contains(x.Address) && seen.Add(x.Address)).Select(x => x.ToString()));
        }
        ToBox.Text = Format(toList);

        var quoted = string.Join("\n", BodyText(m).Replace("\r\n", "\n").Split('\n').Select(l => "> " + l));
        BodyBox.Text = "\n" + SignatureBlock + "\n\n" + header + quoted;
    }

    // ------------------------------------------------------------ Anhänge

    void Attach_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true, Title = "Dateien anhängen" };
        if (dlg.ShowDialog(this) != true) return;
        foreach (var f in dlg.FileNames)
            _attachments.Add(new AttachmentEntry { Name = Path.GetFileName(f), Path = f, Size = new FileInfo(f).Length });

        var total = _attachments.Sum(a => a.Size);
        if (total > 20 * 1024 * 1024)
            Status.Text = $"Achtung: Anhänge zusammen {AttachmentEntry.FormatSize(total)} – manche Server lehnen das ab.";
    }

    void RemoveAttachment_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AttachmentEntry a) _attachments.Remove(a);
    }

    // ------------------------------------------------------------ Senden

    static bool TryParseList(string text, out InternetAddressList list)
    {
        list = new InternetAddressList();
        var t = text.Replace(';', ',').Trim().Trim(',');
        if (t.Length == 0) return true;
        if (!InternetAddressList.TryParse(t, out var parsed)) return false;
        if (parsed.Mailboxes.Any(m => !m.Address.Contains('@'))) return false;
        list = parsed;
        return true;
    }

    async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (_sending) return;
        if (FromBox.SelectedItem is not MailAccount acc) return;
        var client = _clients.First(c => c.Account == acc);

        if (!TryParseList(ToBox.Text, out var to) || to.Count == 0)
        {
            MessageBox.Show(this, "Bitte mindestens einen gültigen Empfänger eingeben.", "Senden", MessageBoxButton.OK, MessageBoxImage.Information);
            ToBox.Focus();
            return;
        }
        if (!TryParseList(CcBox.Text, out var cc))
        {
            MessageBox.Show(this, "Die Cc-Adresse ist ungültig.", "Senden", MessageBoxButton.OK, MessageBoxImage.Information);
            CcBox.Focus();
            return;
        }
        if (string.IsNullOrWhiteSpace(SubjectBox.Text) &&
            MessageBox.Show(this, "Ohne Betreff senden?", "Senden", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var msg = new MimeMessage();
        msg.From.Add(new MailboxAddress(string.IsNullOrWhiteSpace(acc.SenderName) ? acc.Email : acc.SenderName, acc.Email));
        msg.To.AddRange(to);
        msg.Cc.AddRange(cc);
        msg.Subject = SubjectBox.Text.Trim();

        if (_original?.MessageId != null && _mode is ComposeMode.Reply or ComposeMode.ReplyAll)
        {
            msg.InReplyTo = _original.MessageId;
            foreach (var r in _original.References) msg.References.Add(r);
            msg.References.Add(_original.MessageId);
        }

        var bb = new BodyBuilder { TextBody = BodyBox.Text };
        try
        {
            foreach (var a in _attachments)
            {
                if (a.Path != null) bb.Attachments.Add(a.Path);
                else if (a.Entity != null) bb.Attachments.Add(a.Entity);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Anhang konnte nicht gelesen werden: " + ex.Message, "Senden", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        msg.Body = bb.ToMessageBody();

        _sending = true;
        SendBtn.IsEnabled = false;
        Status.Text = "Wird gesendet …";
        try
        {
            await client.SendAsync(msg);
            _sent = true;
            _onSent?.Invoke(client);
            Close();
        }
        catch (Exception ex)
        {
            Status.Text = "";
            MessageBox.Show(this, "Die E-Mail konnte nicht gesendet werden.\n\n" + MailboxClient.Friendly(ex),
                "Senden fehlgeschlagen", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _sending = false;
            SendBtn.IsEnabled = true;
        }
    }

    void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_sent) return;
        if (_sending) { e.Cancel = true; return; }
        var dirty = BodyBox.Text != _initialBody || (_mode == ComposeMode.New && (ToBox.Text.Length > 0 || SubjectBox.Text.Length > 0)) || _attachments.Count > 0 && _mode != ComposeMode.Forward;
        if (dirty && MessageBox.Show(this, "E-Mail verwerfen?", "Schließen", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            e.Cancel = true;
    }
}
