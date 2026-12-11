using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace HarborShell;

// Native WPF rendering: no embedded browser, JavaScript runtime or Electron.
public sealed class TerminalView : FrameworkElement
{
    public TerminalScreen Screen { get; } = new();
    public event Action<string>? Input;
    public event Action<int, int>? TerminalResized;
    public event Action? SettingsChanged;
    private readonly Dictionary<int, SolidColorBrush> brushes = [];
    private double terminalFontSize = 15, cellWidth = 9, lineHeight = 21;
    private int scrollOffset;
    private (int Row, int Col)? selectionStart, selectionEnd;
    private bool light;
    private const double Inset = 16;
    public double TerminalFontSize
    {
        get => terminalFontSize;
        set { terminalFontSize = Math.Clamp(value, 11, 26); MeasureCells(); ResizeTerminal(); InvalidateVisual(); }
    }
    public bool LightTheme { get => light; set { light = value; InvalidateVisual(); } }
    public TerminalView()
    {
        Focusable = true; Cursor = Cursors.IBeam; ClipToBounds = true;
        InputMethod.SetIsInputMethodEnabled(this, true);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Screen.Reply += s => Input?.Invoke(s);
        SizeChanged += (_, _) => ResizeTerminal();
        GotFocus += (_, _) => InvalidateVisual(); LostFocus += (_, _) => InvalidateVisual();
        MeasureCells();
    }
    private FormattedText Format(string text, Brush brush, bool bold = false) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Consolas, Cascadia Mono, Microsoft YaHei UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), terminalFontSize, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    private void MeasureCells() { var text = Format("M", Brushes.White); cellWidth = text.WidthIncludingTrailingWhitespace; lineHeight = Math.Ceiling(text.Height + 3); }
    private void ResizeTerminal()
    {
        if (ActualWidth <= Inset * 2 || ActualHeight <= Inset * 2) return;
        int cols = Math.Clamp((int)((ActualWidth - Inset * 2) / cellWidth), 2, 500), rows = Math.Clamp((int)((ActualHeight - Inset * 2) / lineHeight), 2, 200);
        if (cols == Screen.Columns && rows == Screen.Rows) return;
        Screen.Resize(cols, rows); TerminalResized?.Invoke(cols, rows); InvalidateVisual();
    }
    private Brush Rgb(int value)
    {
        if (!brushes.TryGetValue(value, out var result)) { result = new SolidColorBrush(Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value)); result.Freeze(); if (brushes.Count > 1024) brushes.Clear(); brushes[value] = result; }
        return result;
    }
    private int DefaultBackground => light ? 0xf6f8fc : 0x0b1421;
    private int DefaultForeground => light ? 0x22364e : 0xd5e1f3;
    private int FirstRow => Math.Max(0, Screen.LineCount - Screen.Rows - scrollOffset);
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Rgb(DefaultBackground), null, new Rect(RenderSize));
        var start = selectionStart; var end = selectionEnd;
        if (start != null && end != null && Compare(start.Value, end.Value) > 0) (start, end) = (end, start);
        for (int row = 0; row < Screen.Rows; row++)
        {
            var line = Screen.GetLine(FirstRow + row);
            for (int col = 0; col < Math.Min(line.Length, Screen.Columns); col++)
            {
                var c = line[col]; int fg = c.Foreground < 0 ? DefaultForeground : c.Foreground, bg = c.Background < 0 ? DefaultBackground : c.Background;
                if (c.Inverse) (fg, bg) = (bg, fg);
                bool selected = start != null && end != null && Compare((FirstRow + row, col), start.Value) >= 0 && Compare((FirstRow + row, col), end.Value) <= 0;
                var rect = new Rect(Inset + col * cellWidth, Inset + row * lineHeight, cellWidth, lineHeight);
                if (selected) dc.DrawRectangle(Rgb(light ? 0xcbdcf4 : 0x304e75), null, rect);
                else if (bg != DefaultBackground) dc.DrawRectangle(Rgb(bg), null, rect);
                if (!c.Continuation && !string.IsNullOrWhiteSpace(c.Text)) dc.DrawText(Format(c.Text, Rgb(fg), c.Bold), new Point(rect.X, rect.Y));
            }
        }
        if (scrollOffset == 0 && Screen.CursorVisible)
        {
            var cursor = new Rect(Inset + Screen.CursorColumn * cellWidth, Inset + Screen.CursorRow * lineHeight, cellWidth, lineHeight);
            if (IsKeyboardFocused) dc.DrawRectangle(Rgb(0x5d9ef8), null, new Rect(cursor.X, cursor.Bottom - 2, cursor.Width, 2));
            else dc.DrawRectangle(null, new Pen(Rgb(0x59728f), 1), cursor);
        }
        if (scrollOffset > 0) dc.DrawText(Format($"↑ 回看 {scrollOffset} 行 · End 返回底部", Rgb(0x82a4cb)), new Point(Math.Max(Inset, ActualWidth - 310), 2));
    }
    public void Append(string text) { Screen.Feed(text); scrollOffset = Math.Min(scrollOffset, Screen.HistoryCount); InvalidateVisual(); }
    public void Clear() { Screen.Reset(); scrollOffset = 0; selectionStart = selectionEnd = null; InvalidateVisual(); }
    public void ClearDisplay() { Screen.ClearDisplay(); scrollOffset = 0; selectionStart = selectionEnd = null; InvalidateVisual(); }
    private void Send(string text) { scrollOffset = 0; selectionStart = selectionEnd = null; Input?.Invoke(text); InvalidateVisual(); }
    protected override void OnTextInput(TextCompositionEventArgs e) { base.OnTextInput(e); if (e.Text.Length > 0) { Send(e.Text); e.Handled = true; } }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        if (ctrl && shift && key == Key.C) { CopySelection(); e.Handled = true; return; }
        if (ctrl && shift && key == Key.V || shift && key == Key.Insert) { PasteClipboard(); e.Handled = true; return; }
        if (ctrl && key is Key.OemPlus or Key.Add or Key.OemMinus or Key.Subtract) { TerminalFontSize += key is Key.OemPlus or Key.Add ? 1 : -1; SettingsChanged?.Invoke(); e.Handled = true; return; }
        if (shift && key is Key.PageUp or Key.PageDown) { scrollOffset = Math.Clamp(scrollOffset + (key == Key.PageUp ? Screen.Rows - 1 : 1 - Screen.Rows), 0, Screen.HistoryCount); InvalidateVisual(); e.Handled = true; return; }
        if (!ctrl && !alt && key == Key.End && scrollOffset > 0) { scrollOffset = 0; InvalidateVisual(); e.Handled = true; return; }
        string? data = null;
        if (ctrl && key >= Key.A && key <= Key.Z) data = ((char)(key - Key.A + 1)).ToString();
        else if (ctrl && key == Key.Space) data = "\0";
        else if (ctrl && key == Key.OemOpenBrackets) data = "\x1b";
        else if (ctrl && key == Key.OemBackslash) data = "\x1c";
        else if (ctrl && key == Key.OemCloseBrackets) data = "\x1d";
        else
        {
            string Arrow(string suffix) => ctrl ? "\x1b[1;5" + suffix : "\x1b" + (Screen.ApplicationCursor ? "O" : "[") + suffix;
            data = key switch
            {
                Key.Enter => "\r", Key.Back => "\x7f", Key.Tab => shift ? "\x1b[Z" : "\t", Key.Escape => "\x1b",
                Key.Up => Arrow("A"), Key.Down => Arrow("B"), Key.Right => Arrow("C"), Key.Left => Arrow("D"),
                Key.Home => Arrow("H"), Key.End => Arrow("F"), Key.Insert => "\x1b[2~", Key.Delete => "\x1b[3~", Key.PageUp => "\x1b[5~", Key.PageDown => "\x1b[6~",
                Key.F1 => "\x1bOP", Key.F2 => "\x1bOQ", Key.F3 => "\x1bOR", Key.F4 => "\x1bOS", Key.F5 => "\x1b[15~", Key.F6 => "\x1b[17~", Key.F7 => "\x1b[18~", Key.F8 => "\x1b[19~", Key.F9 => "\x1b[20~", Key.F10 => "\x1b[21~", Key.F11 => "\x1b[23~", Key.F12 => "\x1b[24~", _ => null
            };
        }
        if (data != null) { Send(alt ? "\x1b" + data : data); e.Handled = true; }
        else if (alt && key >= Key.A && key <= Key.Z) { Send("\x1b" + (shift ? key.ToString() : key.ToString().ToLowerInvariant())); e.Handled = true; }
    }
    public string SelectedText()
    {
        if (selectionStart == null || selectionEnd == null) return "";
        var a = selectionStart.Value; var b = selectionEnd.Value; if (Compare(a, b) > 0) (a, b) = (b, a);
        var lines = new List<string>();
        for (int r = a.Row; r <= Math.Min(b.Row, Screen.LineCount - 1); r++)
        {
            var line = Screen.GetLine(r); int left = r == a.Row ? a.Col : 0, right = Math.Min(line.Length - 1, r == b.Row ? b.Col : line.Length - 1);
            lines.Add(string.Concat(line.Skip(left).Take(Math.Max(0, right - left + 1)).Where(c => !c.Continuation).Select(c => c.Text)).TrimEnd());
        }
        return string.Join(Environment.NewLine, lines);
    }
    public void CopySelection() { var text = SelectedText(); if (text.Length > 0) try { Clipboard.SetText(text); } catch (System.Runtime.InteropServices.ExternalException) { } }
    public void PasteClipboard()
    {
        try
        {
            if (!Clipboard.ContainsText()) return;
            string text = Clipboard.GetText().Replace("\r\n", "\n").Replace('\r', '\n');
            // Remove paste delimiters so clipboard contents cannot escape bracketed-paste mode.
            text = text.Replace("\x1b", "");
            if (text.Contains('\n') && MessageBox.Show(Window.GetWindow(this), "粘贴内容包含多行，可能执行多条命令。确认发送到当前服务器？", "确认多行粘贴", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Send(Screen.BracketedPaste ? "\x1b[200~" + text + "\x1b[201~" : text.Replace('\n', '\r'));
        }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }
    private static int Compare((int Row, int Col) a, (int Row, int Col) b) => a.Row == b.Row ? a.Col.CompareTo(b.Col) : a.Row.CompareTo(b.Row);
    private (int Row, int Col) Hit(Point point) => (Math.Clamp(FirstRow + (int)((point.Y - Inset) / lineHeight), 0, Screen.LineCount - 1), Math.Clamp((int)((point.X - Inset) / cellWidth), 0, Screen.Columns - 1));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); selectionStart = selectionEnd = Hit(e.GetPosition(this)); CaptureMouse(); e.Handled = true; InvalidateVisual(); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) { selectionEnd = Hit(e.GetPosition(this)); InvalidateVisual(); } }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) ReleaseMouseCapture(); }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { TerminalFontSize += Math.Sign(e.Delta); SettingsChanged?.Invoke(); } else scrollOffset = Math.Clamp(scrollOffset + Math.Sign(e.Delta) * 3, 0, Screen.HistoryCount); e.Handled = true; InvalidateVisual(); }
    public bool FindNext(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return false;
        int from = selectionEnd?.Row + 1 ?? 0;
        for (int i = 0; i < Screen.LineCount; i++)
        {
            int row = (from + i) % Screen.LineCount; var line = Screen.GetLine(row);
            var builder = new StringBuilder(); var cellAt = new List<int>();
            for (int c = 0; c < line.Length; c++) if (!line[c].Continuation) { string text = line[c].Text ?? " "; builder.Append(text); for (int j = 0; j < text.Length; j++) cellAt.Add(c); }
            int index = builder.ToString().IndexOf(query, StringComparison.CurrentCultureIgnoreCase);
            if (index < 0) continue;
            selectionStart = (row, cellAt[index]); selectionEnd = (row, cellAt[Math.Min(cellAt.Count - 1, index + query.Length - 1)]);
            scrollOffset = Math.Clamp(Screen.LineCount - Screen.Rows - row + Screen.Rows / 2, 0, Screen.HistoryCount); InvalidateVisual(); return true;
        }
        return false;
    }
}
