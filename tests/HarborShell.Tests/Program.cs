using HarborShell;

var checks = new List<(string Name, Action Run)>
{
    ("plain text and cursor", () => { var t = new TerminalScreen(12, 4); t.Feed("abc"); if (TerminalScreen.LineText(t.GetLine(0)) != "abc" || t.CursorColumn != 3) throw new Exception("cursor"); }),
    ("ansi color and reset", () => { var t = new TerminalScreen(12, 4); t.Feed("\x1b[31mred\x1b[0m plain"); var line = t.GetLine(0); if (line[0].Foreground != TerminalScreen.Palette(1) || line[4].Foreground != -1) throw new Exception("color"); }),
    ("cursor positioning and erase", () => { var t = new TerminalScreen(12, 4); t.Feed("hello\x1b[2DXX\x1b[2K"); if (TerminalScreen.LineText(t.GetLine(0)) != "") throw new Exception("erase"); }),
    ("scroll history", () => { var t = new TerminalScreen(8, 2); t.Feed("one\r\ntwo\r\nthree"); if (t.HistoryCount != 1 || TerminalScreen.LineText(t.GetLine(0)) != "one" || TerminalScreen.LineText(t.GetLine(2)) != "three") throw new Exception("scroll"); }),
    ("wide unicode", () => { var t = new TerminalScreen(8, 2); t.Feed("中a"); if (!t.GetLine(0)[1].Continuation || t.CursorColumn != 3) throw new Exception("wide"); }),
    ("alternate screen", () => { var t = new TerminalScreen(8, 2); t.Feed("main\x1b[?1049halt\x1b[?1049l"); if (!TerminalScreen.LineText(t.GetLine(0)).StartsWith("main")) throw new Exception("alternate"); }),
    ("bracketed paste mode", () => { var t = new TerminalScreen(8, 2); t.Feed("\x1b[?2004h"); if (!t.BracketedPaste) throw new Exception("paste"); }),
    ("local clear retains negotiated terminal modes", () => { var t = new TerminalScreen(8, 2); t.Feed("\x1b[?2004h\x1b[?1htext"); t.ClearDisplay(); if (!t.BracketedPaste || !t.ApplicationCursor || t.GetText() != "") throw new Exception("clear reset remote modes"); }),
    ("split escape and surrogate packets", () => { var t = new TerminalScreen(12, 4); t.Feed("\x1b[38;2;12;"); t.Feed("34;56m"); t.Feed("\ud83d"); t.Feed("\ude80"); if (t.GetLine(0)[0].Text != "🚀" || t.GetLine(0)[0].Foreground != 0x0c2238 || !t.GetLine(0)[1].Continuation) throw new Exception("packet parsing"); }),
    ("overwrite carriage return", () => { var t = new TerminalScreen(12, 4); t.Feed("progress 90%\rOK\x1b[K"); if (TerminalScreen.LineText(t.GetLine(0)) != "OK") throw new Exception("CR overwrite"); }),
    ("scroll region leaves header intact", () => { var t = new TerminalScreen(12, 4); t.Feed("header\x1b[2;4r\x1b[4;1Hbottom\r\nnew"); if (TerminalScreen.LineText(t.GetLine(0)) != "header" || t.HistoryCount != 0 || TerminalScreen.LineText(t.GetLine(3)) != "new") throw new Exception("scroll region"); }),
    ("cursor reply", () => { var t = new TerminalScreen(12, 4); string reply = ""; t.Reply += s => reply = s; t.Feed("\x1b[3;4H\x1b[6n"); if (reply != "\x1b[3;4R") throw new Exception("DSR"); }),
    ("OSC title is consumed", () => { var t = new TerminalScreen(12, 4); t.Feed("a\x1b]0;remote title\x1b\\b"); if (TerminalScreen.LineText(t.GetLine(0)) != "ab") throw new Exception("OSC"); }),
    ("resize truncates wide cell cleanly", () => { var t = new TerminalScreen(8, 2); t.Feed("abc中"); t.Resize(4, 2); if (TerminalScreen.LineText(t.GetLine(0)) != "abc") throw new Exception("resize"); }),
    ("credential store round trip and redaction", () => {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "harbor-shell-test-" + Guid.NewGuid().ToString("N"));
        try {
            var store = new SettingsStore(dir); var p = new SessionProfile { Host = "localhost", Username = "tester", Password = "test-only-password", Passphrase = "test-only-passphrase", RememberPassword = true };
            store.Upsert(p); var json = System.IO.File.ReadAllText(store.FilePath); if (json.Contains(p.Password) || json.Contains(p.Passphrase)) throw new Exception("plaintext credentials");
            store = new SettingsStore(dir); store.Load(); var restored = store.Hydrate(store.Data.Sessions.Single()); if (restored.Password != p.Password || restored.Passphrase != p.Passphrase) throw new Exception("DPAPI round trip");
            restored.RememberPassword = false; store.Upsert(restored); store.Load(); if (store.Hydrate(store.Data.Sessions.Single()).Password != "") throw new Exception("forget credentials");
        } finally { System.IO.Directory.Delete(dir, true); }
    }),
};
var failed = new List<string>();
foreach (var check in checks) { try { check.Run(); Console.WriteLine("PASS " + check.Name); } catch (Exception e) { failed.Add(check.Name + ": " + e.Message); Console.WriteLine("FAIL " + failed[^1]); } }
if (failed.Count > 0) { Console.Error.WriteLine(string.Join(Environment.NewLine, failed)); return 1; }
Console.WriteLine($"{checks.Count} checks passed");
if (args.Length > 0 && args[0] == "--integration") return Integration.Run(args[1]);
if (args.Length > 0 && args[0] == "--render") return VisualChecks.Run(args[1]);
return 0;
