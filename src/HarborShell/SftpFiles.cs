using System.IO;
using Renci.SshNet;

namespace HarborShell;

public sealed record RemoteEntry(string Name, string Path, bool Directory, bool Link, long Size)
{
    public string Kind => Directory ? "文件夹" : Link ? "链接" : "文件";
    public string SizeText => Directory ? "—" : Size < 1024 ? Size + " B" : Size < 1048576 ? $"{Size / 1024d:0.#} KB" : $"{Size / 1048576d:0.#} MB";
}
public sealed class SftpFiles : IDisposable
{
    private SftpClient? client;
    private readonly List<PrivateKeyFile> keys = [];
    public string Home => client?.WorkingDirectory ?? "/";
    public void Connect(SessionProfile profile, Func<string, bool> verify)
    {
        var methods = new List<AuthenticationMethod>();
        if (profile.KeyPath.Length > 0) { var key = profile.Passphrase.Length > 0 ? new PrivateKeyFile(profile.KeyPath, profile.Passphrase) : new PrivateKeyFile(profile.KeyPath); keys.Add(key); methods.Add(new PrivateKeyAuthenticationMethod(profile.Username, key)); }
        if (profile.Password.Length > 0 || methods.Count == 0) methods.Add(new PasswordAuthenticationMethod(profile.Username, profile.Password));
        client = new SftpClient(new ConnectionInfo(profile.Host, profile.Port, profile.Username, methods.ToArray()) { Timeout = TimeSpan.FromSeconds(15) }) { OperationTimeout = TimeSpan.FromSeconds(30), KeepAliveInterval = TimeSpan.FromSeconds(15) };
        client.HostKeyReceived += (_, e) => e.CanTrust = verify(SshSession.Fingerprint(e.HostKey));
        client.Connect();
    }
    public static string Normalize(string path)
    {
        if (!path.StartsWith('/') || path.Any(char.IsControl)) throw new ArgumentException("请输入以 / 开头的远程路径。");
        var parts = new List<string>(); foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries)) { if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); } else if (part != ".") parts.Add(part); }
        return "/" + string.Join('/', parts);
    }
    public static string Join(string path, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.Any(c => c is '/' or '\\' || char.IsControl(c))) throw new ArgumentException("无效的文件名。");
        return Normalize(path.TrimEnd('/') + "/" + name);
    }
    public static string Parent(string path) { path = Normalize(path); return path == "/" ? "/" : path[..Math.Max(1, path.LastIndexOf('/'))]; }
    public List<RemoteEntry> List(string path) => client!.ListDirectory(Normalize(path)).Where(e => e.Name is not ("." or "..")).Select(e => new RemoteEntry(e.Name, Join(path, e.Name), e.IsDirectory, e.IsSymbolicLink, e.Length)).OrderByDescending(e => e.Directory).ThenBy(e => e.Name).ToList();
    // Create-new transfers never replace existing files. Temporary output is committed after a complete copy.
    public void Upload(string local, string remote, Action<long> progress, CancellationToken token)
    {
        string temp = remote + ".harbor-" + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            if (client!.Exists(remote)) throw new IOException("同名远程文件已存在，请更换文件名。");
            using (var input = File.OpenRead(local)) using (var output = client.Open(temp, FileMode.CreateNew, FileAccess.Write)) Copy(input, output, progress, token);
            token.ThrowIfCancellationRequested(); if (client.Exists(remote)) throw new IOException("目标文件已存在。"); client.RenameFile(temp, remote);
        }
        finally { try { if (client!.IsConnected && client.Exists(temp)) client.DeleteFile(temp); } catch { } }
    }
    public void Download(string remote, string local, Action<long> progress, CancellationToken token)
    {
        if (File.Exists(local)) throw new IOException("本地文件已存在，请选择其他名称。");
        string temp = local + ".harbor-" + Guid.NewGuid().ToString("N") + ".part";
        try { using (var input = client!.OpenRead(remote)) using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) Copy(input, output, progress, token); token.ThrowIfCancellationRequested(); File.Move(temp, local, false); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static void Copy(Stream input, Stream output, Action<long> progress, CancellationToken token)
    {
        var bytes = new byte[65536]; long total = 0;
        while (true) { token.ThrowIfCancellationRequested(); int n = input.Read(bytes); if (n == 0) break; token.ThrowIfCancellationRequested(); output.Write(bytes, 0, n); total += n; progress(total); }
        output.Flush();
    }
    public void Dispose() { client?.Dispose(); foreach (var k in keys) k.Dispose(); }
}
