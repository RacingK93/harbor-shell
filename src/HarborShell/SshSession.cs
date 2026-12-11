using System.Security.Cryptography;
using System.Text;
using Renci.SshNet;

namespace HarborShell;

public sealed class SshSession : IDisposable
{
    public static string Fingerprint(byte[] key) => "SHA256:" + Convert.ToBase64String(SHA256.HashData(key)).TrimEnd('=');
    private SshClient? client;
    private ShellStream? stream;
    private readonly List<PrivateKeyFile> keys = [];
    private readonly object writeGate = new();
    private int disposed, ended;
    public bool IsConnected => disposed == 0 && ended == 0 && client?.IsConnected == true && stream?.CanWrite == true;
    public string? ServerVersion => client?.ConnectionInfo.ServerVersion;
    public event Action<string>? Output;
    public event Action<Exception>? Faulted;
    public event Action? Closed;
    public void Connect(SessionProfile profile, Func<string, bool> verifyHost)
    {
        if (disposed != 0) throw new ObjectDisposedException(nameof(SshSession));
        if (client != null) throw new InvalidOperationException("请为每次连接创建独立 SSH 会话。");
        try
        {
        var methods = new List<AuthenticationMethod>();
        if (profile.KeyPath.Length > 0)
        {
            var key = profile.Passphrase.Length > 0 ? new PrivateKeyFile(profile.KeyPath, profile.Passphrase) : new PrivateKeyFile(profile.KeyPath);
            keys.Add(key);
            methods.Add(new PrivateKeyAuthenticationMethod(profile.Username, key));
        }
        if (profile.Password.Length > 0 || methods.Count == 0) methods.Add(new PasswordAuthenticationMethod(profile.Username, profile.Password));
        var info = new ConnectionInfo(profile.Host, profile.Port, profile.Username, methods.ToArray()) { Timeout = TimeSpan.FromSeconds(20) };
        client = new SshClient(info) { KeepAliveInterval = TimeSpan.FromSeconds(15) };
        client.HostKeyReceived += (_, e) => e.CanTrust = verifyHost(Fingerprint(e.HostKey));
        client.ErrorOccurred += (_, e) => { if (disposed == 0) { Faulted?.Invoke(e.Exception); End(); } };
        client.Connect();
        stream = client.CreateShellStream("xterm-256color", 120, 36, 900, 600, 4096);
        _ = Task.Run(ReadLoop);
        }
        catch { Dispose(); throw; }
    }
    private void ReadLoop()
    {
        try
        {
            var buffer = new byte[8192];
            var decoder = Encoding.UTF8.GetDecoder();
            var chars = new char[Encoding.UTF8.GetMaxCharCount(buffer.Length)];
            var shell = stream!;
            while (disposed == 0)
            {
                var count = shell.Read(buffer, 0, buffer.Length);
                if (count == 0) break;
                if (count > 0)
                {
                    int written = decoder.GetChars(buffer, 0, count, chars, 0, false);
                    Output?.Invoke(new string(chars, 0, written));
                }
            }
        }
        catch (Exception ex) { if (disposed == 0) Faulted?.Invoke(ex); }
        finally { End(); }
    }
    private void End() { if (Interlocked.Exchange(ref ended, 1) == 0 && disposed == 0) Closed?.Invoke(); }
    public void Write(string text) { lock (writeGate) { if (!IsConnected || stream == null) throw new InvalidOperationException("SSH 会话尚未连接。"); var bytes = Encoding.UTF8.GetBytes(text); stream.Write(bytes, 0, bytes.Length); stream.Flush(); } }
    public void Resize(uint columns, uint rows) { try { stream?.ChangeWindowSize(columns, rows, 0, 0); } catch { } }
    public void Dispose() { if (Interlocked.Exchange(ref disposed, 1) != 0) return; try { stream?.Dispose(); } finally { client?.Dispose(); foreach (var key in keys) key.Dispose(); keys.Clear(); } }
}
