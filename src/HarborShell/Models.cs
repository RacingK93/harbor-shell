using System.Text.Json.Serialization;

namespace HarborShell;

public sealed class SessionProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Group { get; set; } = "我的服务器";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string Username { get; set; } = "";
    public string KeyPath { get; set; } = "";
    public bool RememberPassword { get; set; }
    public string? Secret { get; set; }
    public DateTime? LastConnected { get; set; }
    [JsonIgnore] public string Password { get; set; } = "";
    [JsonIgnore] public string Passphrase { get; set; } = "";
    [JsonIgnore] public string Detail => $"{Username}@{Host}:{Port}";
    [JsonIgnore] public string Endpoint => $"{Host.ToLowerInvariant()}:{Port}";
    public SessionProfile Copy() => (SessionProfile)MemberwiseClone();
    public void Validate()
    {
        Host = Host.Trim(); Username = Username.Trim(); Name = Name.Trim(); Group = Group.Trim();
        if (Host.Length == 0 || Host.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '/' or '\\')) throw new ArgumentException("请输入有效的主机名或 IP 地址。");
        if (Port is < 1 or > 65535) throw new ArgumentException("端口必须在 1–65535 之间。");
        if (Username.Length == 0 || Username.Any(char.IsControl)) throw new ArgumentException("请输入用户名。");
        if (Name.Length == 0) Name = Host;
        if (Group.Length == 0) Group = "我的服务器";
        if (KeyPath.Length > 0 && !System.IO.File.Exists(KeyPath)) throw new ArgumentException("找不到指定的私钥文件。");
    }
}

public sealed class ShellSettings
{
    public int SchemaVersion { get; set; } = 1;
    public List<SessionProfile> Sessions { get; set; } = [];
    public Dictionary<string, string> KnownHosts { get; set; } = [];
    public double FontSize { get; set; } = 15;
    public string TerminalTheme { get; set; } = "深海";
}
