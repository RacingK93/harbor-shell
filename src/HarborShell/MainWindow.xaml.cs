using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace HarborShell;

public partial class MainWindow : Window
{
    private readonly SettingsStore store = new();
    private readonly List<TerminalTab> tabs = [];
    private readonly System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool closing;
    private TerminalTab? Current => TerminalTabs.SelectedItem is TabItem item ? tabs.FirstOrDefault(t => t.Tab == item) : null;
    public MainWindow()
    {
        InitializeComponent(); Style = (Style)FindResource(typeof(Window)); Title = $"Harbor Shell v{App.Version} · SSH 终端";
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/HarborShell;component/Assets/icon.ico"));
        timer.Tick += (_, _) => UpdateControls(); timer.Start();
        PreviewKeyDown += (_, e) => { if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.W) { if (Current != null) CloseTab(Current); e.Handled = true; } };
    }
    private void WindowLoaded(object sender, RoutedEventArgs e)
    {
        try { store.Load(); RefreshSessions(); Status("准备就绪 · 双击会话开始连接"); }
        catch (Exception ex) { MessageBox.Show(this, "无法读取配置：" + ex.Message + "\n为避免覆盖原配置，程序将退出。", "Harbor Shell", MessageBoxButton.OK, MessageBoxImage.Error); Close(); }
    }
    private void RefreshSessions()
    {
        if (SessionTree == null || SearchBox == null) return;
        var term = SearchBox.Text.Trim(); SessionTree.Items.Clear();
        foreach (var group in store.Data.Sessions.Where(s => (s.Name + " " + s.Host + " " + s.Username).Contains(term, StringComparison.CurrentCultureIgnoreCase)).GroupBy(s => s.Group).OrderBy(g => g.Key))
        {
            var item = new SessionGroup(group.Key);
            foreach (var profile in group.OrderBy(s => s.Name)) item.Sessions.Add(new SessionNode(profile));
            SessionTree.Items.Add(item);
        }
        UpdateControls();
    }
    private void UpdateControls()
    {
        if (TerminalTabs == null || SendButton == null) return;
        var current = Current; bool connected = current?.Session?.IsConnected == true;
        ConnectionState.Text = $"● {tabs.Count(t => t.Session?.IsConnected == true)} 个活动会话";
        SendButton.IsEnabled = connected; ClearButton.IsEnabled = current != null; CommandBox.IsEnabled = connected;
        DisconnectButton.IsEnabled = connected; ReconnectButton.IsEnabled = current != null && !current.Connecting && !connected;
        WelcomePanel.Visibility = tabs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (current != null) WorkspaceHint.Text = $"{current.Profile.Detail} · {(current.Connecting ? "正在连接" : connected ? "SSH 已加密" : "已断开")}";
    }
    private void SearchChanged(object sender, TextChangedEventArgs e) => RefreshSessions();
    private void SessionSelected(object sender, RoutedPropertyChangedEventArgs<object> e) { if (e.NewValue is SessionNode node && Current == null) WorkspaceHint.Text = node.Detail; }
    private void SessionDoubleClick(object sender, MouseButtonEventArgs e) => ConnectSelectedClick(sender, e);
    private void ConnectSelectedClick(object sender, RoutedEventArgs e) { if (SessionTree.SelectedItem is SessionNode node) StartSaved(node.Profile); }
    private void NewSessionClick(object sender, RoutedEventArgs e) => ShowSession(null);
    private void EditSelectedClick(object sender, RoutedEventArgs e) { if (SessionTree.SelectedItem is SessionNode node) ShowSession(node.Profile); }
    private void ManageClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        AddMenu(menu, "新建 SSH 会话", () => ShowSession(null));
        AddMenu(menu, "编辑选中会话", () => { if (SessionTree.SelectedItem is SessionNode n) ShowSession(n.Profile); });
        AddMenu(menu, "复制选中会话", () => DuplicateClick(sender, e));
        AddMenu(menu, "删除选中会话", () => DeleteClick(sender, e));
        AddMenu(menu, "导入 Harbor SFTP 站点", () => ImportClick(sender, e)); OpenMenu(menu, sender);
    }
    private SessionProfile HydrateForEdit(SessionProfile source)
    {
        try { return store.Hydrate(source); }
        catch (InvalidOperationException) { var p = source.Copy(); p.Secret = null; p.RememberPassword = false; Status("原凭据无法解密，请重新输入。"); return p; }
    }
    private void ShowSession(SessionProfile? source)
    {
        var dialog = new SessionDialog(this, source == null ? null : HydrateForEdit(source));
        if (dialog.ShowDialog() != true) return;
        try { store.Upsert(dialog.Result); RefreshSessions(); if (dialog.ConnectNow) _ = ConnectAsync(dialog.Result); }
        catch (Exception ex) { ShowError(ex, "保存会话"); }
    }
    private void StartSaved(SessionProfile saved)
    {
        try
        {
            var profile = store.Hydrate(saved);
            if (profile.KeyPath.Length == 0 && profile.Password.Length == 0) ShowSession(saved);
            else _ = ConnectAsync(profile);
        }
        catch (Exception) { ShowSession(saved); }
    }
    internal TerminalTab CreateTab(SessionProfile profile)
    {
        var tab = new TerminalTab(profile.Copy());
        tab.View.TerminalFontSize = store.Data.FontSize; tab.View.LightTheme = store.Data.TerminalTheme == "浅色";
        tab.View.Input += text => { if (tab.Session?.IsConnected == true) try { tab.Session.Write(text); } catch (Exception ex) { Status(ex.Message); } };
        tab.View.TerminalResized += (cols, rows) => { var s = tab.Session; _ = Task.Run(() => s?.Resize((uint)cols, (uint)rows)); };
        tab.View.SettingsChanged += () => { store.Data.FontSize = tab.View.TerminalFontSize; SavePreferences(); };
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock { Text = profile.Name, VerticalAlignment = VerticalAlignment.Center });
        var close = new Button { Content = "×", Padding = new Thickness(6, 0, 6, 0), MinHeight = 22, Margin = new Thickness(10, 0, 0, 0), Style = (Style)FindResource("FlatButton"), ToolTip = "关闭会话 · Ctrl+W" };
        close.Click += (_, e) => { e.Handled = true; CloseTab(tab); }; header.Children.Add(close); tab.Tab.Header = header;
        var menu = new ContextMenu(); AddMenu(menu, "断开连接", () => Disconnect(tab)); AddMenu(menu, "重新连接", () => { if (!tab.Connecting && tab.Session?.IsConnected != true) _ = ConnectAsync(tab.Profile, tab); }); AddMenu(menu, "关闭标签", () => CloseTab(tab)); tab.Tab.ContextMenu = menu;
        var terminalMenu = new ContextMenu(); AddMenu(terminalMenu, "复制选区 · Ctrl+Shift+C", tab.View.CopySelection); AddMenu(terminalMenu, "粘贴 · Ctrl+Shift+V", tab.View.PasteClipboard); AddMenu(terminalMenu, "导出终端文本…", () => Export(tab)); tab.View.ContextMenu = terminalMenu;
        tabs.Add(tab); TerminalTabs.Items.Add(tab.Tab); TerminalTabs.SelectedItem = tab.Tab; UpdateControls(); return tab;
    }
    internal async Task ConnectAsync(SessionProfile profile, TerminalTab? existing = null)
    {
        var tab = existing;
        try
        {
            profile.Validate(); tab ??= CreateTab(profile);
            if (tab.Connecting || tab.Session?.IsConnected == true) { TerminalTabs.SelectedItem = tab.Tab; return; }
            tab.Profile = profile.Copy(); tab.Connecting = true; tab.View.Clear();
            var old = tab.Session; tab.Session = null; if (old != null) await Task.Run(old.Dispose);
            var session = new SshSession(); tab.Session = session;
            // Keep output and disconnect callbacks attached only to their own connection generation.
            session.Output += text => Dispatcher.BeginInvoke(() => { if (!closing && tab.Session == session) tab.View.Append(text); });
            session.Faulted += ex => Dispatcher.BeginInvoke(() => { if (!closing && tab.Session == session) Status("SSH：" + ex.Message); });
            session.Closed += () => Dispatcher.BeginInvoke(() => { if (!closing && tab.Session == session) { Status("服务器已关闭终端通道。"); UpdateControls(); } });
            Status($"正在连接 {profile.Detail}…"); UpdateControls();
            await Task.Run(() => session.Connect(profile, fingerprint => Dispatcher.Invoke(() => !closing && VerifyHost(profile, fingerprint))));
            if (closing || !tabs.Contains(tab)) { await Task.Run(session.Dispose); return; }
            session.Resize((uint)tab.Screen.Columns, (uint)tab.Screen.Rows);
            profile.LastConnected = DateTime.Now;
            var saved = store.Data.Sessions.FirstOrDefault(s => s.Id == profile.Id);
            if (saved != null) { saved.LastConnected = profile.LastConnected; store.Save(); }
            Status($"已连接 {profile.Detail} · {session.ServerVersion}"); tab.View.Focus();
        }
        catch (Exception ex)
        {
            if (tab?.Session is SshSession failed) { tab.Session = null; await Task.Run(failed.Dispose); }
            if (!closing) { Status("连接失败：" + ex.Message); ShowError(ex, "SSH 连接失败"); }
        }
        finally { if (tab != null) tab.Connecting = false; if (!closing) { RefreshSessions(); UpdateControls(); } }
    }
    private bool VerifyHost(SessionProfile profile, string fingerprint)
    {
        store.Data.KnownHosts.TryGetValue(profile.Endpoint, out var known);
        if (known == fingerprint) return true;
        bool changed = known != null;
        string message = $"服务器：{profile.Host}:{profile.Port}\n\n新指纹：{fingerprint}\n\n" + (changed ? $"已保存的指纹：{known}\n\n服务器身份发生变化，请向管理员核实原因。" : "首次连接，请向管理员核对服务器的 SHA256 指纹。") + "\n\n确认信任并保存此指纹吗？";
        if (MessageBox.Show(this, message, changed ? "警告：服务器指纹已变更" : "验证服务器身份", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
        store.Trust(profile.Endpoint, fingerprint); return true;
    }
    private async void Disconnect(TerminalTab tab)
    {
        if (tab.Connecting) return;
        var session = tab.Session; tab.Session = null; UpdateControls();
        if (session != null) await Task.Run(session.Dispose);
        Status($"已断开 {tab.Profile.Name}");
    }
    private void DisconnectClick(object sender, RoutedEventArgs e) { if (Current != null) Disconnect(Current); }
    private void ReconnectClick(object sender, RoutedEventArgs e) { if (Current is TerminalTab tab && !tab.Connecting && tab.Session?.IsConnected != true) _ = ConnectAsync(tab.Profile, tab); }
    private void CloseTab(TerminalTab tab)
    {
        if (tab.Connecting) { Status("正在连接，请等待连接完成后关闭标签。"); return; }
        if (tab.Session?.IsConnected == true && MessageBox.Show(this, $"断开并关闭“{tab.Profile.Name}”？", "关闭会话", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var session = tab.Session; tab.Session = null; tabs.Remove(tab); TerminalTabs.Items.Remove(tab.Tab); _ = Task.Run(() => session?.Dispose()); UpdateControls();
    }
    private void TabChanged(object sender, SelectionChangedEventArgs e) => UpdateControls();
    private void CommandKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; SendCommand(); }
        else if (e.Key is Key.Up or Key.Down && Current is TerminalTab tab && tab.History.Count > 0)
        { tab.HistoryIndex = Math.Clamp(tab.HistoryIndex + (e.Key == Key.Up ? -1 : 1), 0, tab.History.Count); CommandBox.Text = tab.HistoryIndex == tab.History.Count ? "" : tab.History[tab.HistoryIndex]; CommandBox.CaretIndex = CommandBox.Text.Length; e.Handled = true; }
    }
    private void SendCommandClick(object sender, RoutedEventArgs e) => SendCommand();
    private void SendCommand()
    {
        var current = Current; if (current?.Session?.IsConnected != true || CommandBox.Text.Length == 0) return;
        try { string command = CommandBox.Text; current.Session.Write(command + "\r"); if (current.History.LastOrDefault() != command) current.History.Add(command); if (current.History.Count > 100) current.History.RemoveAt(0); current.HistoryIndex = current.History.Count; CommandBox.Clear(); }
        catch (Exception ex) { Status(ex.Message); }
    }
    private void ClearTerminalClick(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        Current.View.ClearDisplay();
        try { if (Current.Session?.IsConnected == true) Current.Session.Write("\x0c"); }
        catch (Exception ex) { Status(ex.Message); }
    }
    private void DuplicateClick(object sender, RoutedEventArgs e)
    {
        if (SessionTree.SelectedItem is not SessionNode node) return;
        var p = HydrateForEdit(node.Profile); p.Id = Guid.NewGuid().ToString("N"); p.Name += " 副本"; ShowSession(p);
    }
    private void DeleteClick(object sender, RoutedEventArgs e)
    {
        if (SessionTree.SelectedItem is not SessionNode node) return;
        if (MessageBox.Show(this, $"删除本机会话“{node.Name}”？", "删除会话", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try { store.Delete(node.Profile.Id); RefreshSessions(); } catch (Exception ex) { ShowError(ex, "删除会话"); }
    }
    private void ImportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "导入 Harbor 的 SFTP 站点（仅连接信息）", Filter = "Harbor 配置|settings-dotnet.json;settings.json|JSON 配置|*.json", InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "harbor-transfer") };
        if (dialog.ShowDialog(this) != true) return;
        try { int count = store.ImportHarbor(dialog.FileName); RefreshSessions(); Status($"已导入 {count} 个 SSH 会话，请编辑会话填写凭据。"); } catch (Exception ex) { ShowError(ex, "导入站点"); }
    }
    private void AppearanceClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var size in new[] { 13, 15, 17, 19, 22 }) { var value = size; AddMenu(menu, $"字号 {value}", () => { store.Data.FontSize = value; foreach (var t in tabs) t.View.TerminalFontSize = value; SavePreferences(); }); }
        menu.Items.Add(new Separator());
        foreach (var theme in new[] { "深海", "浅色" }) { var value = theme; AddMenu(menu, value + "终端", () => { store.Data.TerminalTheme = value; foreach (var t in tabs) t.View.LightTheme = value == "浅色"; SavePreferences(); }); }
        OpenMenu(menu, sender);
    }
    private void MoreClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu(); AddMenu(menu, "查找终端文本…", Find); AddMenu(menu, "导出当前终端文本…", () => { if (Current != null) Export(Current); }); AddMenu(menu, "打开 SFTP 文件浏览器…", OpenSftp); AddMenu(menu, "关闭当前标签", () => { if (Current != null) CloseTab(Current); }); OpenMenu(menu, sender);
    }
    private void Find()
    {
        if (Current == null) return;
        var dialog = new TextPrompt(this, "查找终端文本", "输入要查找的文字");
        if (dialog.ShowDialog() == true) Status(Current.View.FindNext(dialog.Value) ? "已定位匹配文本。" : "没有找到匹配文本。");
    }
    private void Export(TerminalTab tab)
    {
        var dialog = new SaveFileDialog { Title = "导出终端文本（可能包含服务器输出中的敏感信息）", Filter = "文本文件|*.txt", FileName = $"terminal-{DateTime.Now:yyyyMMdd-HHmmss}.txt" };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, tab.Screen.GetText()); Status("终端文本已导出。"); } catch (Exception ex) { ShowError(ex, "导出终端"); }
    }
    private void OpenSftp()
    {
        var current = Current;
        if (current?.Session?.IsConnected != true) { Status("请先建立 SSH 会话。"); return; }
        var profile = current.Profile.Copy();
        new SftpWindow(this, profile, fingerprint => VerifyHost(profile, fingerprint)).Show();
    }
    private void SavePreferences() { try { store.Save(); } catch (Exception ex) { Status("保存设置失败：" + ex.Message); } }
    private static void AddMenu(ContextMenu menu, string label, Action action) { var item = new MenuItem { Header = label }; item.Click += (_, _) => action(); menu.Items.Add(item); }
    private static void OpenMenu(ContextMenu menu, object sender) { if (sender is FrameworkElement target) menu.PlacementTarget = target; menu.IsOpen = true; }
    private void Status(string text) => StatusText.Text = text;
    private void ShowError(Exception ex, string title) => MessageBox.Show(this, ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    private async void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (closing) return;
        if (OwnedWindows.OfType<SftpWindow>().Any(w => w.IsBusy)) { e.Cancel = true; Status("SFTP 窗口正在操作，请先完成或取消传输后退出。"); return; }
        if (tabs.Any(t => t.Connecting)) { e.Cancel = true; Status("正在连接服务器，请等待完成后退出。"); return; }
        if (tabs.Any(t => t.Session?.IsConnected == true) && MessageBox.Show(this, "断开所有活动会话并退出？", "退出 Harbor Shell", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) { e.Cancel = true; return; }
        e.Cancel = true; closing = true; timer.Stop(); IsEnabled = false;
        await Task.WhenAll(tabs.Select(t => Task.Run(() => t.Session?.Dispose()))); Close();
    }
}
