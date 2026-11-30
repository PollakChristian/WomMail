using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows;

namespace WomMail.Models;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name!);
        return true;
    }

    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

// ---------------------------------------------------------------- Konten & Einstellungen

public enum AccountKind { Imap, Outlook }
public enum SecurityMode { Ssl, StartTls, None }

public class MailAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public AccountKind Kind { get; set; }
    public string DisplayName { get; set; } = "";
    public string SenderName { get; set; } = "";
    public string Email { get; set; } = "";
    public string UserName { get; set; } = "";
    public string ProtectedPassword { get; set; } = "";
    public string ImapHost { get; set; } = "";
    public int ImapPort { get; set; } = 993;
    public SecurityMode ImapSecurity { get; set; } = SecurityMode.Ssl;
    public string SmtpHost { get; set; } = "";
    public int SmtpPort { get; set; } = 587;
    public SecurityMode SmtpSecurity { get; set; } = SecurityMode.StartTls;
    public bool SaveSentCopy { get; set; } = true;
    public string Signature { get; set; } = "";
    public string? MsalAccountId { get; set; }

    [JsonIgnore] public string Title => string.IsNullOrWhiteSpace(DisplayName) ? Email : DisplayName;
    [JsonIgnore] public string KindText => Kind == AccountKind.Outlook ? "Outlook / Microsoft 365" : "IMAP";

    public MailAccount Clone() => (MailAccount)MemberwiseClone();
}

/// <summary>Was beim PDF-Export mit den Anhängen passiert.</summary>
public enum PdfAttachmentMode { Embed, Separate, None }

public class AppSettings
{
    public List<MailAccount> Accounts { get; set; } = new();
    public string OutlookClientId { get; set; } = "";
    public int RefreshMinutes { get; set; } = 5;
    public bool LoadRemoteImages { get; set; }
    public PdfAttachmentMode PdfAttachments { get; set; } = PdfAttachmentMode.Embed;
    public bool OpenPdfAfterSave { get; set; } = true;
    public string? LastPdfFolder { get; set; }
    /// <summary>VirusTotal-API-Schlüssel (mit DPAPI verschlüsselt).</summary>
    public string VirusTotalKey { get; set; } = "";
}

// ---------------------------------------------------------------- Aufgaben

public enum TaskFilter { Today, Planned, Important, All, Done }

public class TaskItem : Observable
{
    string _title = "", _notes = "";
    DateTime? _due;
    bool _important, _done;
    DateTime? _doneAt;
    string? _source;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime Created { get; set; } = DateTime.Now;

    public string Title { get => _title; set => Set(ref _title, value); }
    public string Notes { get => _notes; set { if (Set(ref _notes, value)) Raise(nameof(HasNotes)); } }
    public bool Important { get => _important; set => Set(ref _important, value); }
    public string? Source { get => _source; set => Set(ref _source, value); }
    public DateTime? DoneAt { get => _doneAt; set => Set(ref _doneAt, value); }

    public DateTime? Due
    {
        get => _due;
        set { if (Set(ref _due, value?.Date)) { Raise(nameof(DueText)); Raise(nameof(IsOverdue)); Raise(nameof(HasDue)); } }
    }

    public bool Done
    {
        get => _done;
        set
        {
            if (!Set(ref _done, value)) return;
            DoneAt = value ? DateTime.Now : null;
            Raise(nameof(IsOverdue));
        }
    }

    [JsonIgnore] public bool HasDue => _due.HasValue;
    [JsonIgnore] public bool HasNotes => !string.IsNullOrWhiteSpace(_notes);
    [JsonIgnore] public bool IsOverdue => !_done && _due.HasValue && _due.Value < DateTime.Today;
    [JsonIgnore] public bool IsToday => _due.HasValue && _due.Value == DateTime.Today;

    [JsonIgnore]
    public string DueText
    {
        get
        {
            if (!_due.HasValue) return "";
            var d = _due.Value;
            var diff = (d - DateTime.Today).Days;
            return diff switch
            {
                0 => "Heute",
                1 => "Morgen",
                -1 => "Gestern",
                < -1 => $"Überfällig seit {d:dd.MM.}",
                < 7 => d.ToString("dddd"),
                _ => d.ToString("ddd, dd.MM.yyyy")
            };
        }
    }
}

// ---------------------------------------------------------------- E-Mail

public enum FolderRole { Inbox, Drafts, Sent, Archive, Junk, Trash, Other }

public record FolderInfo(string FullName, string Name, FolderRole Role, int Depth);

public class MailHeader : Observable
{
    bool _seen;
    public uint Uid { get; init; }
    public string Who { get; init; } = "";
    public string WhoAddress { get; init; } = "";
    public string Subject { get; init; } = "";
    public DateTimeOffset Date { get; init; }
    public bool HasAttachments { get; init; }
    public bool Flagged { get; init; }
    public bool Seen { get => _seen; set => Set(ref _seen, value); }

    public string DateText
    {
        get
        {
            var local = Date.LocalDateTime;
            if (local.Date == DateTime.Today) return local.ToString("HH:mm");
            if (local.Date > DateTime.Today.AddDays(-6)) return local.ToString("ddd HH:mm");
            return local.ToString("dd.MM.yy");
        }
    }
}

// ---------------------------------------------------------------- Seitenleiste

public enum NavKind { Header, Account, Folder, TaskFilter }

public class NavItem : Observable
{
    int _count;
    string _label = "";

    public NavKind Kind { get; init; }
    public string Glyph { get; init; } = "";
    public MailAccount? Account { get; init; }
    public FolderInfo? Folder { get; init; }
    public TaskFilter Filter { get; init; }
    public int Depth { get; init; }

    public string Label { get => _label; set => Set(ref _label, value); }
    public int Count { get => _count; set { if (Set(ref _count, value)) { Raise(nameof(CountText)); Raise(nameof(HasCount)); } } }
    public string CountText => _count > 999 ? "999+" : _count.ToString();
    public bool HasCount => _count > 0;
    public bool Selectable => Kind is NavKind.Folder or NavKind.TaskFilter;
    public Thickness Indent => new(12 + Depth * 14, 0, 8, 0);
}
