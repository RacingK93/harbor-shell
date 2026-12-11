using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using HarborShell;

internal static class Integration
{
    public static int Run(string configPath)
    {
        using var config = JsonDocument.Parse(File.ReadAllText(configPath)); var c = config.RootElement;
        var root = c.GetProperty("root").GetString()!; int port = c.GetProperty("port").GetInt32();
        var profile = new SessionProfile { Host = "127.0.0.1", Port = port, Username = "tester", Password = "test-password" };
        var checks = new List<(string Name, Action Run)>();
        var expected = c.GetProperty("fingerprint").GetString();
        bool Verify(string value) => value == expected;
        checks.Add(("SSH host key rejection", () => { using var s = new SshSession(); bool rejected = false; try { s.Connect(profile, _ => false); } catch { rejected = true; } Assert(rejected && !s.IsConnected, "Untrusted host was accepted"); }));
        checks.Add(("SSH invalid password", () => { using var s = new SshSession(); var bad = profile.Copy(); bad.Password = "incorrect"; bool rejected = false; try { s.Connect(bad, Verify); } catch { rejected = true; } Assert(rejected, "Bad password accepted"); }));
        checks.Add(("SSH interactive UTF8, control keys, resize, exit", () =>
        {
            using var s = new SshSession(); using var outputSignal = new AutoResetEvent(false); using var closed = new ManualResetEventSlim(false);
            var received = new System.Text.StringBuilder(); var sync = new object();
            s.Output += text => { lock (sync) received.Append(text); outputSignal.Set(); }; s.Closed += closed.Set;
            s.Connect(profile, Verify);
            void WaitFor(string text)
            {
                var until = DateTime.UtcNow.AddSeconds(8);
                while (DateTime.UtcNow < until) { lock (sync) { if (received.ToString().Contains(text)) return; } outputSignal.WaitOne(50); }
                throw new Exception("Missing output: " + text);
            }
            WaitFor("tester@fixture"); s.Write("whoami\r"); WaitFor("AUTH:tester");
            s.Write("unicode\r"); WaitFor("中文🚀"); s.Write("\x03"); WaitFor("INTERRUPTED");
            s.Resize(93, 27); WaitFor("SIZE:93x27"); s.Write("exit\r"); Assert(closed.Wait(8000), "Shell close was not detected"); Assert(!s.IsConnected, "Closed channel still connected");
        }));
        checks.Add(("SSH encrypted private key authentication", () =>
        {
            using var s = new SshSession(); var key = profile.Copy(); key.Password = ""; key.KeyPath = c.GetProperty("keyPath").GetString()!; key.Passphrase = "test-passphrase";
            s.Connect(key, Verify); Assert(s.IsConnected, "Key auth failed");
        }));
        checks.Add(("SFTP browse, round trip, conflict and cancellation", () =>
        {
            using var sftp = new SftpFiles(); var p = profile.Copy(); p.Port = c.GetProperty("sftpPort").GetInt32(); sftp.Connect(p, _ => true);
            Assert(sftp.List("/").Any(e => e.Name == "welcome.txt"), "Fixture directory missing");
            string source = Path.Combine(root, "source.bin"), downloaded = Path.Combine(root, "downloaded.bin");
            File.WriteAllBytes(source, RandomNumberGenerator.GetBytes(256 * 1024 + 31));
            sftp.Upload(source, "/roundtrip.bin", _ => { }, CancellationToken.None);
            sftp.Download("/roundtrip.bin", downloaded, _ => { }, CancellationToken.None);
            Assert(SHA256.HashData(File.ReadAllBytes(source)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(downloaded))), "Transfer hash differs");
            bool rejected = false; try { sftp.Upload(source, "/roundtrip.bin", _ => { }, CancellationToken.None); } catch (IOException) { rejected = true; } Assert(rejected, "Upload overwrote existing file");
            rejected = false; try { sftp.Download("/roundtrip.bin", downloaded, _ => { }, CancellationToken.None); } catch (IOException) { rejected = true; } Assert(rejected, "Download overwrote existing file");
            using var cancel = new CancellationTokenSource(); bool canceled = false;
            try { sftp.Upload(source, "/canceled.bin", _ => cancel.Cancel(), cancel.Token); } catch (OperationCanceledException) { canceled = true; }
            Assert(canceled && !sftp.List("/").Any(e => e.Name.StartsWith("canceled.bin")), "Canceled upload left a file");
            using var downloadCancel = new CancellationTokenSource(); canceled = false;
            string cancelPath = Path.Combine(root, "cancel-download.bin");
            try { sftp.Download("/roundtrip.bin", cancelPath, _ => downloadCancel.Cancel(), downloadCancel.Token); } catch (OperationCanceledException) { canceled = true; }
            Assert(canceled && !Directory.EnumerateFiles(root, "cancel-download.bin*").Any(), "Canceled download left a file");
        }));
        int failures = 0;
        foreach (var check in checks) { try { check.Run(); Console.WriteLine("PASS " + check.Name); } catch (Exception ex) { failures++; Console.WriteLine("FAIL " + check.Name + ": " + ex); } }
        Console.WriteLine($"{checks.Count - failures}/{checks.Count} protocol scenarios passed"); return failures == 0 ? 0 : 1;
    }
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
