using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace HarborShell;

public sealed class SftpWindow : Window
{
    private readonly SftpFiles files = new();
    private readonly TextBox path = new();
    private readonly ListView list = new() { Background = System.Windows.Media.Brushes.White, Foreground = System.Windows.Media.Brushes.Black };
    private readonly TextBlock status = new() { Margin = new Thickness(8), Text = "正在连接 SFTP…" };
    private readonly StackPanel toolbar = new() { Orientation = Orientation.Horizontal };
    private readonly Button cancel;
    private CancellationTokenSource? cancellation;
    private string current = "/";
    private bool busy, connected, closing;
    public bool IsBusy => busy;
    public SftpWindow(Window owner, SessionProfile profile, Func<string, bool> verify)
    {
        Owner = owner; Style = (Style)Application.Current.FindResource(typeof(Window)); Title = $"SFTP · {profile.Detail}"; Width = 900; Height = 650; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(16) }; Content = root;
        DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar);
        AddButton("上一级", () => Navigate(SftpFiles.Parent(current))); AddButton("刷新", () => Navigate(current)); AddButton("上传文件…", Upload); AddButton("下载选中文件…", Download);
        cancel = new Button { Content = "取消传输", IsEnabled = false }; cancel.Click += (_, _) => cancellation?.Cancel(); toolbar.Children.Add(cancel);
        var pathRow = new DockPanel { Margin = new Thickness(3, 10, 3, 10) }; DockPanel.SetDock(pathRow, Dock.Top); root.Children.Add(pathRow);
        var go = new Button { Content = "转到" }; go.Click += (_, _) => Navigate(path.Text); DockPanel.SetDock(go, Dock.Right); pathRow.Children.Add(go); pathRow.Children.Add(path); path.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Navigate(path.Text); };
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var view = new GridView(); view.Columns.Add(new GridViewColumn { Header = "名称", DisplayMemberBinding = new Binding("Name"), Width = 430 }); view.Columns.Add(new GridViewColumn { Header = "类型", DisplayMemberBinding = new Binding("Kind"), Width = 110 }); view.Columns.Add(new GridViewColumn { Header = "大小", DisplayMemberBinding = new Binding("SizeText"), Width = 130 }); list.View = view; root.Children.Add(list);
        list.MouseDoubleClick += (_, _) => { if (list.SelectedItem is RemoteEntry entry && entry.Directory && !entry.Link) Navigate(entry.Path); };
        Loaded += async (_, _) => { await Run(async () => { await Task.Run(() => files.Connect(profile, fp => Dispatcher.Invoke(() => !closing && verify(fp)))); connected = true; await Load(files.Home); }); };
        Closing += OnClosing;
    }
    private void AddButton(string title, Action action) { var button = new Button { Content = title }; button.Click += (_, _) => action(); toolbar.Children.Add(button); }
    private async void Navigate(string target) { if (busy || !connected) return; await Run(() => Load(target)); }
    private async Task Load(string target) { var normalized = SftpFiles.Normalize(target); var entries = await Task.Run(() => files.List(normalized)); current = normalized; path.Text = current; list.ItemsSource = entries; status.Text = $"{entries.Count} 个项目 · 双击文件夹打开 · 上传下载不会覆盖同名文件"; }
    private async Task Run(Func<Task> action)
    {
        if (busy) return; busy = true; list.IsEnabled = path.IsEnabled = false;
        foreach (UIElement element in toolbar.Children) element.IsEnabled = element == cancel;
        try { await action(); }
        catch (OperationCanceledException) { status.Text = "传输已取消，临时文件已清理。"; }
        catch (Exception ex) { status.Text = ex.Message; if (!closing) MessageBox.Show(this, ex.Message, "SFTP", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { busy = false; list.IsEnabled = path.IsEnabled = true; foreach (UIElement element in toolbar.Children) element.IsEnabled = element != cancel; cancellation?.Dispose(); cancellation = null; }
    }
    private async void Upload()
    {
        if (busy || !connected) return; var dialog = new OpenFileDialog { Title = "上传文件（不覆盖同名文件）" }; if (dialog.ShowDialog(this) != true) return;
        await Run(async () => { cancellation = new(); string destination = SftpFiles.Join(current, System.IO.Path.GetFileName(dialog.FileName)); status.Text = "正在上传…"; await Task.Run(() => files.Upload(dialog.FileName, destination, Progress, cancellation.Token)); await Load(current); });
    }
    private async void Download()
    {
        if (busy || !connected || list.SelectedItem is not RemoteEntry entry || entry.Directory || entry.Link) return;
        var dialog = new SaveFileDialog { Title = "下载文件（请选择不存在的文件名）", FileName = entry.Name, Filter = "所有文件|*.*" }; if (dialog.ShowDialog(this) != true) return;
        await Run(async () => { cancellation = new(); status.Text = "正在下载…"; await Task.Run(() => files.Download(entry.Path, dialog.FileName, Progress, cancellation.Token)); status.Text = "下载完成：" + dialog.FileName; });
    }
    private void Progress(long bytes) => Dispatcher.BeginInvoke(() => status.Text = $"已传输 {bytes / 1048576d:0.00} MB");
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (busy) { e.Cancel = true; cancellation?.Cancel(); status.Text = "请等待当前操作结束后关闭窗口。"; return; }
        closing = true; _ = Task.Run(files.Dispose);
    }
}
