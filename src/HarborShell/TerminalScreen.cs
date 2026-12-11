using System.Globalization;
using System.Text;

namespace HarborShell;

public readonly record struct TerminalCell(string Text = " ", int Foreground = -1, int Background = -1, bool Bold = false, bool Inverse = false, bool Continuation = false);

// A bounded VT screen. Parsing is incremental: SSH packet boundaries may split any sequence or Unicode rune.
public sealed class TerminalScreen
{
    private enum Parser { Text, Escape, Csi, Osc, OscEscape, Charset }
    private Parser parser;
    private readonly StringBuilder sequence = new();
    private readonly List<TerminalCell[]> history = [];
    private TerminalCell[][] normal, alternate;
    private TerminalCell[][] Lines => AlternateScreen ? alternate : normal;
    private int x, y, savedX, savedY, normalX, normalY, scrollTop, scrollBottom;
    private int fg = -1, bg = -1;
    private bool bold, inverse, pendingWrap, autoWrap = true, originMode;
    private char? highSurrogate;
    public int Columns { get; private set; }
    public int Rows { get; private set; }
    public int CursorColumn => x;
    public int CursorRow => y;
    public bool CursorVisible { get; private set; } = true;
    public bool AlternateScreen { get; private set; }
    public bool ApplicationCursor { get; private set; }
    public bool BracketedPaste { get; private set; }
    public int HistoryCount => AlternateScreen ? 0 : history.Count;
    public int LineCount => HistoryCount + Rows;
    public event Action<string>? Reply;
    public TerminalScreen(int columns = 100, int rows = 30)
    {
        Columns = Math.Max(2, columns); Rows = Math.Max(2, rows);
        normal = NewGrid(); alternate = NewGrid(); scrollBottom = Rows - 1;
    }
    private TerminalCell Blank => new(" ", fg, bg, bold, inverse);
    private TerminalCell[] NewLine() => Enumerable.Repeat(new TerminalCell(" "), Columns).ToArray();
    private TerminalCell[][] NewGrid() => Enumerable.Range(0, Rows).Select(_ => NewLine()).ToArray();
    public TerminalCell[] GetLine(int absoluteRow) => absoluteRow < HistoryCount ? history[Math.Clamp(absoluteRow, 0, history.Count - 1)] : Lines[Math.Clamp(absoluteRow - HistoryCount, 0, Rows - 1)];
    public void Resize(int columns, int rows)
    {
        columns = Math.Clamp(columns, 2, 500); rows = Math.Clamp(rows, 2, 200);
        if (columns == Columns && rows == Rows) return;
        var oldNormal = normal; var oldAlternate = alternate; Columns = columns; Rows = rows;
        normal = NewGrid(); alternate = NewGrid();
        CopyGrid(oldNormal, normal); CopyGrid(oldAlternate, alternate);
        x = Math.Min(x, Columns - 1); y = Math.Min(y, Rows - 1); scrollTop = 0; scrollBottom = Rows - 1; pendingWrap = false;
    }
    private static void CopyGrid(TerminalCell[][] from, TerminalCell[][] to)
    {
        for (int r = 0; r < Math.Min(from.Length, to.Length); r++)
        {
            Array.Copy(from[r], to[r], Math.Min(from[r].Length, to[r].Length));
            int last = to[r].Length - 1;
            if (to[r][last].Text is string text && text.EnumerateRunes().Any(c => IsWide(c.Value))) to[r][last] = new TerminalCell(" ");
        }
    }
    public void ClearHistory() => history.Clear();
    public void ClearDisplay()
    {
        history.Clear();
        for (int row = 0; row < Rows; row++) Array.Fill(Lines[row], Blank);
        x = y = 0; pendingWrap = false;
    }
    public void Reset()
    {
        fg = bg = -1; bold = inverse = pendingWrap = false; autoWrap = CursorVisible = true;
        AlternateScreen = ApplicationCursor = BracketedPaste = originMode = false;
        normal = NewGrid(); alternate = NewGrid(); history.Clear(); x = y = savedX = savedY = normalX = normalY = scrollTop = 0;
        scrollBottom = Rows - 1; parser = Parser.Text; sequence.Clear(); highSurrogate = null;
    }
    public void Feed(string text)
    {
        foreach (var ch in text)
        {
            if (parser == Parser.Osc) { if (ch == '\a') parser = Parser.Text; else if (ch == '\x1b') parser = Parser.OscEscape; continue; }
            if (parser == Parser.OscEscape) { parser = ch == '\\' ? Parser.Text : Parser.Osc; continue; }
            if (ch == '\x1b') { parser = Parser.Escape; sequence.Clear(); continue; }
            if (ch == '\x18' || ch == '\x1a') { parser = Parser.Text; sequence.Clear(); continue; }
            if (parser == Parser.Charset) { parser = Parser.Text; continue; }
            if (parser == Parser.Escape)
            {
                parser = ch switch { '[' => Parser.Csi, ']' => Parser.Osc, '(' or ')' or '*' or '+' => Parser.Charset, _ => Parser.Text };
                switch (ch) { case '7': SaveCursor(); break; case '8': RestoreCursor(); break; case 'D': LineFeed(); break; case 'E': x = 0; LineFeed(); break; case 'M': ReverseIndex(); break; case 'c': Reset(); break; }
                continue;
            }
            if (parser == Parser.Csi)
            {
                if (ch >= '@' && ch <= '~') { Execute(ch, sequence.ToString()); sequence.Clear(); parser = Parser.Text; }
                else if (sequence.Length < 128) sequence.Append(ch);
                else { parser = Parser.Text; sequence.Clear(); }
                continue;
            }
            if (ch < ' ' || ch == '\x7f')
            {
                switch (ch) { case '\r': x = 0; pendingWrap = false; break; case '\n': case '\v': case '\f': LineFeed(); break; case '\b': x = Math.Max(0, x - 1); pendingWrap = false; break; case '\t': x = Math.Min(Columns - 1, (x / 8 + 1) * 8); pendingWrap = false; break; }
                continue;
            }
            if (char.IsHighSurrogate(ch)) { highSurrogate = ch; continue; }
            if (highSurrogate is char high && char.IsLowSurrogate(ch)) { Put(new Rune(high, ch)); highSurrogate = null; }
            else { highSurrogate = null; Put(new Rune(char.IsSurrogate(ch) ? '\uFFFD' : ch)); }
        }
    }
    private void Put(Rune rune)
    {
        var category = Rune.GetUnicodeCategory(rune);
        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format)
        {
            int previous = Math.Max(0, x - (pendingWrap ? 0 : 1));
            if (Lines[y][previous].Continuation && previous > 0) previous--;
            var cell = Lines[y][previous]; Lines[y][previous] = cell with { Text = cell.Text + rune }; return;
        }
        int width = IsWide(rune.Value) ? 2 : 1;
        if (pendingWrap || width == 2 && x == Columns - 1) { if (autoWrap) { x = 0; LineFeed(); } pendingWrap = false; }
        ClearWideAt(y, x);
        Lines[y][x] = new(rune.ToString(), fg, bg, bold, inverse);
        if (width == 2 && x + 1 < Columns) { ClearWideAt(y, x + 1); Lines[y][x + 1] = new("", fg, bg, bold, inverse, true); }
        x += width;
        if (x >= Columns) { x = Columns - 1; pendingWrap = autoWrap; }
    }
    public static bool IsWide(int c) => c >= 0x1100 && (c <= 0x115f || c is 0x2329 or 0x232a || c >= 0x2e80 && c <= 0xa4cf || c >= 0xac00 && c <= 0xd7a3 || c >= 0xf900 && c <= 0xfaff || c >= 0xfe10 && c <= 0xfe6f || c >= 0xff00 && c <= 0xff60 || c >= 0xffe0 && c <= 0xffe6 || c >= 0x1f300 && c <= 0x1faff || c >= 0x20000 && c <= 0x3fffd);
    private void ClearWideAt(int row, int col)
    {
        if (Lines[row][col].Continuation && col > 0) Lines[row][col - 1] = Blank;
        if (col + 1 < Columns && Lines[row][col + 1].Continuation) Lines[row][col + 1] = Blank;
        Lines[row][col] = Blank;
    }
    private void LineFeed() { pendingWrap = false; if (y == scrollBottom) ScrollUp(1); else y = Math.Min(Rows - 1, y + 1); }
    private void ReverseIndex() { pendingWrap = false; if (y == scrollTop) ScrollDown(1); else y = Math.Max(0, y - 1); }
    private void ScrollUp(int count)
    {
        for (int n = 0; n < Math.Min(count, scrollBottom - scrollTop + 1); n++)
        {
            if (!AlternateScreen && scrollTop == 0 && scrollBottom == Rows - 1) { history.Add(Lines[0]); if (history.Count > 5000) history.RemoveAt(0); }
            for (int r = scrollTop; r < scrollBottom; r++) Lines[r] = Lines[r + 1];
            Lines[scrollBottom] = Enumerable.Repeat(Blank, Columns).ToArray();
        }
    }
    private void ScrollDown(int count)
    {
        for (int n = 0; n < Math.Min(count, scrollBottom - scrollTop + 1); n++) { for (int r = scrollBottom; r > scrollTop; r--) Lines[r] = Lines[r - 1]; Lines[scrollTop] = Enumerable.Repeat(Blank, Columns).ToArray(); }
    }
    private void SaveCursor() { savedX = x; savedY = y; }
    private void RestoreCursor() { x = Math.Clamp(savedX, 0, Columns - 1); y = Math.Clamp(savedY, 0, Rows - 1); pendingWrap = false; }
    private void Execute(char command, string raw)
    {
        bool privateMode = raw.StartsWith('?');
        var p = raw.TrimStart('?', '>', '!').Split(';').Select(s => int.TryParse(s, out var n) ? Math.Clamp(n, 0, 100000) : 0).ToArray();
        int P(int i, int fallback = 1) => i < p.Length && p[i] != 0 ? p[i] : fallback;
        switch (command)
        {
            case 'A': y = Math.Max(originMode ? scrollTop : 0, y - P(0)); break;
            case 'B': case 'e': y = Math.Min(originMode ? scrollBottom : Rows - 1, y + P(0)); break;
            case 'C': case 'a': x = Math.Min(Columns - 1, x + P(0)); break;
            case 'D': x = Math.Max(0, x - P(0)); break;
            case 'E': x = 0; y = Math.Min(Rows - 1, y + P(0)); break;
            case 'F': x = 0; y = Math.Max(0, y - P(0)); break;
            case 'G': case '`': x = Math.Clamp(P(0) - 1, 0, Columns - 1); break;
            case 'd': y = Math.Clamp(P(0) - 1 + (originMode ? scrollTop : 0), originMode ? scrollTop : 0, originMode ? scrollBottom : Rows - 1); break;
            case 'H': case 'f': y = Math.Clamp(P(0) - 1 + (originMode ? scrollTop : 0), originMode ? scrollTop : 0, originMode ? scrollBottom : Rows - 1); x = Math.Clamp(P(1) - 1, 0, Columns - 1); break;
            case 'J': EraseDisplay(p[0]); break;
            case 'K': EraseLine(p[0]); break;
            case 'm': Rendition(p); return;
            case 's': SaveCursor(); break;
            case 'u': RestoreCursor(); break;
            case 'r': if (!privateMode) { int top = Math.Clamp(P(0) - 1, 0, Rows - 1), bottom = Math.Clamp(P(1, Rows) - 1, 0, Rows - 1); if (top < bottom) { scrollTop = top; scrollBottom = bottom; x = 0; y = originMode ? top : 0; } } break;
            case 'S': ScrollUp(P(0)); break;
            case 'T': ScrollDown(P(0)); break;
            case 'L': InsertLines(P(0), true); break;
            case 'M': InsertLines(P(0), false); break;
            case '@': { int n = Math.Min(P(0), Columns - x); Array.Copy(Lines[y], x, Lines[y], x + n, Columns - x - n); Array.Fill(Lines[y], Blank, x, n); break; }
            case 'P': { int n = Math.Min(P(0), Columns - x); Array.Copy(Lines[y], x + n, Lines[y], x, Columns - x - n); Array.Fill(Lines[y], Blank, Columns - n, n); break; }
            case 'X': Array.Fill(Lines[y], Blank, x, Math.Min(P(0), Columns - x)); break;
            case 'h': case 'l': if (privateMode) foreach (var mode in p) Mode(mode, command == 'h'); break;
            case 'n': if (p[0] == 6) Reply?.Invoke($"\x1b[{y + 1};{x + 1}R"); else if (p[0] == 5) Reply?.Invoke("\x1b[0n"); break;
            case 'c': Reply?.Invoke("\x1b[?1;2c"); break;
        }
        pendingWrap = false;
    }
    private void InsertLines(int count, bool insert)
    {
        if (y < scrollTop || y > scrollBottom) return;
        int top = scrollTop; scrollTop = y; if (insert) ScrollDown(count); else ScrollUp(count); scrollTop = top;
    }
    private void EraseDisplay(int mode)
    {
        if (mode == 3) { history.Clear(); return; }
        for (int r = 0; r < Rows; r++)
        {
            if (mode == 2 || mode == 0 && r > y || mode == 1 && r < y) Array.Fill(Lines[r], Blank);
            else if (r == y && mode is 0 or 1) EraseLine(mode);
        }
    }
    private void EraseLine(int mode)
    {
        int start = mode == 0 ? x : 0, end = mode == 1 ? x : Columns - 1;
        for (int c = start; c <= end; c++) ClearWideAt(y, c);
    }
    private void Mode(int mode, bool enabled)
    {
        switch (mode)
        {
            case 1: ApplicationCursor = enabled; break;
            case 6: originMode = enabled; x = 0; y = enabled ? scrollTop : 0; break;
            case 7: autoWrap = enabled; break;
            case 25: CursorVisible = enabled; break;
            case 2004: BracketedPaste = enabled; break;
            case 47: case 1047: case 1049:
                if (enabled && !AlternateScreen) { normalX = x; normalY = y; AlternateScreen = true; alternate = NewGrid(); x = y = 0; }
                else if (!enabled && AlternateScreen) { AlternateScreen = false; x = Math.Min(normalX, Columns - 1); y = Math.Min(normalY, Rows - 1); }
                scrollTop = 0; scrollBottom = Rows - 1; break;
        }
    }
    private void Rendition(int[] codes)
    {
        for (int i = 0; i < codes.Length; i++)
        {
            int c = codes[i];
            switch (c)
            {
                case 0: fg = bg = -1; bold = inverse = false; break;
                case 1: bold = true; break; case 22: bold = false; break;
                case 7: inverse = true; break; case 27: inverse = false; break;
                case 39: fg = -1; break; case 49: bg = -1; break;
                case >= 30 and <= 37: fg = Palette(c - 30); break;
                case >= 40 and <= 47: bg = Palette(c - 40); break;
                case >= 90 and <= 97: fg = Palette(c - 90 + 8); break;
                case >= 100 and <= 107: bg = Palette(c - 100 + 8); break;
                case 38: case 48:
                    int? color = null;
                    if (i + 2 < codes.Length && codes[i + 1] == 5) { color = Palette(Math.Clamp(codes[i + 2], 0, 255)); i += 2; }
                    else if (i + 4 < codes.Length && codes[i + 1] == 2) { color = (Math.Clamp(codes[i + 2], 0, 255) << 16) | (Math.Clamp(codes[i + 3], 0, 255) << 8) | Math.Clamp(codes[i + 4], 0, 255); i += 4; }
                    if (color is int rgb) { if (c == 38) fg = rgb; else bg = rgb; } break;
            }
        }
    }
    public static int Palette(int index)
    {
        int[] basic = [0x1b2638, 0xf07580, 0x80cfa1, 0xe6ca7d, 0x75a9f4, 0xba99ed, 0x70c8d4, 0xd5e1f3, 0x64748b, 0xff98a2, 0xa0e5b9, 0xffe29c, 0x9ec6ff, 0xd8b7ff, 0x95e4ef, 0xffffff];
        if (index < 16) return basic[Math.Max(0, index)];
        if (index >= 232) { int g = 8 + (index - 232) * 10; return g << 16 | g << 8 | g; }
        int n = index - 16; int Level(int a) => a == 0 ? 0 : 55 + a * 40;
        return Level(n / 36) << 16 | Level(n / 6 % 6) << 8 | Level(n % 6);
    }
    public string GetText() => string.Join(Environment.NewLine, Enumerable.Range(0, LineCount).Select(r => LineText(GetLine(r)))).TrimEnd();
    public static string LineText(TerminalCell[] line) => string.Concat(line.Where(c => !c.Continuation).Select(c => c.Text ?? " ")).TrimEnd();
}
