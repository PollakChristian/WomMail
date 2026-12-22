using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using WomMail.Models;

namespace WomMail.Services;

/// <summary>Speichert alles lokal unter %APPDATA%\WomMail.</summary>
public static class Storage
{
    public static string Dir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WomMail");

    public static string LocalDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WomMail");

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static T Load<T>(string file) where T : new()
    {
        var path = Path.Combine(Dir, file);
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? new T();
        }
        catch
        {
            // beschädigte Datei -> mit leeren Daten starten, das Original aber aufheben (das nächste Speichern überschreibt es)
            try { File.Copy(path, path + ".defekt", true); } catch { }
        }
        return new T();
    }

    public static void Save<T>(string file, T data)
    {
        Directory.CreateDirectory(Dir);
        var path = Path.Combine(Dir, file);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(data, Json));
        File.Move(tmp, path, true);
    }

    public static AppSettings Settings { get; private set; } = LoadSettings();

    static AppSettings LoadSettings()
    {
        var s = Load<AppSettings>("settings.json");
        // Vorbelegung der Outlook-App-ID für alle Nutzer: Datei neben der WomMail.exe
        if (string.IsNullOrWhiteSpace(s.OutlookClientId))
        {
            try
            {
                var f = Path.Combine(AppContext.BaseDirectory, "outlook-client-id.txt");
                if (File.Exists(f)) s.OutlookClientId = File.ReadAllText(f).Trim();
            }
            catch { }
        }
        return s;
    }
    public static void SaveSettings() => Save("settings.json", Settings);
}

/// <summary>Passwörter werden mit Windows-DPAPI an das Benutzerkonto gebunden verschlüsselt.</summary>
public static class Secret
{
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("WomMail.v1");

    public static string Protect(string plain) => string.IsNullOrEmpty(plain) ? "" :
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser));

    public static string Unprotect(string data)
    {
        if (string.IsNullOrEmpty(data)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(data), Entropy, DataProtectionScope.CurrentUser)); }
        catch { return ""; }
    }
}

/// <summary>Aufgabenliste mit automatischem Speichern.</summary>
public class TaskStore
{
    public ObservableCollection<TaskItem> Items { get; }
    readonly DispatcherTimer _saveTimer;

    public event Action<string?>? Changed;

    public TaskStore()
    {
        Items = new ObservableCollection<TaskItem>(Storage.Load<List<TaskItem>>("tasks.json"));
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };
        foreach (var t in Items) t.PropertyChanged += OnItemChanged;
        Items.CollectionChanged += (_, e) =>
        {
            if (e.NewItems != null) foreach (TaskItem t in e.NewItems) t.PropertyChanged += OnItemChanged;
            if (e.OldItems != null) foreach (TaskItem t in e.OldItems) t.PropertyChanged -= OnItemChanged;
            ScheduleSave();
        };
    }

    void OnItemChanged(object? s, PropertyChangedEventArgs e) => ScheduleSave(e.PropertyName);

    void ScheduleSave(string? property = null)
    {
        _saveTimer.Stop();
        _saveTimer.Start();
        Changed?.Invoke(property);
    }

    public void SaveNow()
    {
        try { Storage.Save("tasks.json", Items.ToList()); } catch { }
    }
}
