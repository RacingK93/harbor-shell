using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;

namespace HarborShell;

public sealed class SessionDialog : Window
{
    private readonly TextBox name = new(), group = new(), host = new(), port = new(), user = new(), key = new();
    private readonly PasswordBox password = new(), passphrase = new();
    private readonly CheckBox remember = new() { Content = "记住密码（仅当前 Windows 用户可解密）", Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 11, 0, 0) };
    public SessionProfile Result { get; private set; } = new();
    public bool ConnectNow { get; private set; }
    public SessionDialog(Window owner, SessionProfile? source)
    {
        Owner = owner; Style = (Style)Application.Current.FindResource(typeof(Window)); WindowStartupLocation = WindowStartupLocation.CenterOwner; Width = 580; Height = 760; MinHeight = 580; Title = source == null ? "新建 SSH 会话" : "编辑 SSH 会话"; ResizeMode = ResizeMode.CanResize; Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 34, 56));
        Result = source?.Copy() ?? new();
        var root = new DockPanel { Margin = new Thickness(28), Background = Background }; Content = root;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
        var cancel = new Button { Content = "取消", Width = 82 }; cancel.Click += (_, _) => { DialogResult = false; }; buttons.Children.Add(cancel);
        var saveOnly = new Button { Content = "仅保存", Width = 82 }; saveOnly.Click += (_, _) => Save(false); buttons.Children.Add(saveOnly);
        var save = new Button { Content = "保存并连接", Width = 122, Style = (Style)Application.Current.FindResource("Primary") }; save.Click += Save; buttons.Children.Add(save);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; root.Children.Add(scroll); var panel = new StackPanel(); scroll.Content = panel;
        panel.Children.Add(new TextBlock { Text = "SSH 连接设置", FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(new TextBlock { Text = "保存后可从左侧会话列表快速连接。", Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("Muted"), Margin = new Thickness(0, 0, 0, 12) });
        Add(panel, "会话名称", name, Result.Name); Add(panel, "分组", group, Result.Group); Add(panel, "主机 / IP", host, Result.Host);
        var row = new Grid(); row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) }); AddLabel(row, "用户名", 0); user.Text = Result.Username; user.Margin = new Thickness(0,0,12,0); Grid.SetColumn(user, 0); Grid.SetRow(user, 1); row.Children.Add(user); AddLabel(row, "端口", 1); port.Text = Result.Port.ToString(); Grid.SetColumn(port, 1); Grid.SetRow(port, 1); row.Children.Add(port); panel.Children.Add(row);
        AddPassword(panel, "密码（可选，支持密钥认证）", password, Result.Password); Add(panel, "OpenSSH 私钥路径（可选）", key, Result.KeyPath); var browse = new Button { Content = "选择私钥…", HorizontalAlignment = HorizontalAlignment.Left }; browse.Click += (_, _) => { var dialog = new OpenFileDialog { Filter = "OpenSSH 私钥|*.pem;id_rsa;id_ed25519|所有文件|*.*" }; if (dialog.ShowDialog(this) == true) key.Text = dialog.FileName; }; panel.Children.Add(browse); AddPassword(panel, "私钥口令（可选）", passphrase, Result.Passphrase); panel.Children.Add(remember); remember.IsChecked = Result.RememberPassword;
    }
    private static void Add(StackPanel panel, string label, TextBox box, string value) { panel.Children.Add(new Label { Content = label }); box.Text = value; panel.Children.Add(box); }
    private static void AddPassword(StackPanel panel, string label, PasswordBox box, string value) { panel.Children.Add(new Label { Content = label }); box.Password = value; panel.Children.Add(box); }
    private static void AddLabel(Grid row, string text, int column) { var label = new Label { Content = text }; Grid.SetColumn(label, column); Grid.SetRow(label, 0); row.Children.Add(label); }
    private void Save(object? sender, RoutedEventArgs e) => Save(true);
    private void Save(bool connect)
    {
        try { var p = Result; p.Name = name.Text; p.Group = group.Text; p.Host = host.Text; p.Username = user.Text; p.KeyPath = key.Text.Trim(); p.Password = password.Password; p.Passphrase = passphrase.Password; p.RememberPassword = remember.IsChecked == true; p.Port = int.TryParse(port.Text, out var portNumber) ? portNumber : 0; p.Validate(); Result = p; ConnectNow = connect; DialogResult = true; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "检查连接设置", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}

public sealed class TextPrompt : Window
{
    private readonly TextBox box = new();
    public string Value => box.Text;
    public TextPrompt(Window owner, string title, string description, string initial = "")
    {
        Owner = owner; Style = (Style)Application.Current.FindResource(typeof(Window)); Title = title; Width = 470; Height = 210; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new StackPanel { Margin = new Thickness(24) }; Content = root;
        root.Children.Add(new Label { Content = description }); box.Text = initial; root.Children.Add(box);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) }; root.Children.Add(actions);
        var cancel = new Button { Content = "取消", IsCancel = true }; actions.Children.Add(cancel);
        var ok = new Button { Content = "确定", IsDefault = true, Style = (Style)Application.Current.FindResource("Primary") }; ok.Click += (_, _) => { if (!string.IsNullOrWhiteSpace(Value)) DialogResult = true; }; actions.Children.Add(ok);
        Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
    }
}
