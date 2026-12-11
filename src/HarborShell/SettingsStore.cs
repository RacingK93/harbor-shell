using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace HarborShell;

public sealed class SettingsStore
{
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public string DirectoryPath { get; }
    public string FilePath => Path.Combine(DirectoryPath, "settings.json");
    public ShellSettings Data { get; private set; } = new();
    public SettingsStore(string? directory = null) => DirectoryPath = directory ?? Environment.GetEnvironmentVariable("HARBOR_SHELL_DATA_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "harbor-shell");
    public void Load()
    {
        if (!File.Exists(FilePath)) return;
        Data = JsonSerializer.Deserialize<ShellSettings>(File.ReadAllText(FilePath), Json) ?? throw new InvalidDataException("配置文件为空。");
        if (Data.Sessions == null || Data.KnownHosts == null || Data.SchemaVersion != 1) throw new InvalidDataException("配置文件版本或内容无效。");
        Data.FontSize = Math.Clamp(Data.FontSize, 11, 26);
    }
    public void Save()
    {
        Directory.CreateDirectory(DirectoryPath);
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(Data, Json), new UTF8Encoding(false)); File.Move(temporary, FilePath, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public SessionProfile Hydrate(SessionProfile source)
    {
        var result = source.Copy();
        if (string.IsNullOrEmpty(result.Secret)) return result;
        try
        {
            var secret = JsonSerializer.Deserialize<Credentials>(ProtectedData.Unprotect(Convert.FromBase64String(result.Secret), null, DataProtectionScope.CurrentUser), Json);
            result.Password = secret?.Password ?? ""; result.Passphrase = secret?.Passphrase ?? "";
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException) { throw new InvalidOperationException("无法解密此会话凭据，请编辑会话并重新输入。", ex); }
        return result;
    }
    public void Upsert(SessionProfile source)
    {
        source.Validate(); var saved = source.Copy();
        saved.Secret = saved.RememberPassword ? Convert.ToBase64String(ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(new Credentials { Password = saved.Password, Passphrase = saved.Passphrase }, Json), null, DataProtectionScope.CurrentUser)) : null;
        saved.Password = saved.Passphrase = "";
        var index = Data.Sessions.FindIndex(s => s.Id == saved.Id);
        if (index < 0) Data.Sessions.Add(saved); else Data.Sessions[index] = saved;
        Save();
    }
    public void Delete(string id) { Data.Sessions.RemoveAll(s => s.Id == id); Save(); }
    public void Trust(string endpoint, string fingerprint) { Data.KnownHosts[endpoint] = fingerprint; Save(); }
    public int ImportHarbor(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!doc.RootElement.TryGetProperty("sites", out var sites) || sites.ValueKind != JsonValueKind.Array) throw new InvalidDataException("请选择 Harbor 的 settings-dotnet.json 配置文件。");
        var imports = new List<SessionProfile>();
        foreach (var site in sites.EnumerateArray())
        {
            if (site.GetProperty("protocol").GetString() != "sftp") continue;
            string Text(string name) => site.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";
            var p = new SessionProfile { Name = Text("name"), Host = Text("host"), Port = site.GetProperty("port").GetInt32(), Username = Text("username"), KeyPath = Text("keyPath"), Group = "Harbor 导入" };
            // Import only connection metadata; the user explicitly enters credentials in this app.
            p.Validate();
            if (!Data.Sessions.Concat(imports).Any(s => s.Endpoint == p.Endpoint && s.Username == p.Username)) imports.Add(p);
        }
        Data.Sessions.AddRange(imports); Save(); return imports.Count;
    }
    public sealed class Credentials { public string Password { get; set; } = ""; public string Passphrase { get; set; } = ""; }
}
