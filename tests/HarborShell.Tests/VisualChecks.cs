using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HarborShell;

internal static class VisualChecks
{
    public static int Run(string directory)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Directory.CreateDirectory(directory);
                var app = new App(); app.InitializeComponent();
                var window = new MainWindow();
                var root = (FrameworkElement)window.Content;
                Render(root, 1440, 850, Path.Combine(directory, "workspace.png"));
                var profile = new SessionProfile { Name = "Ubuntu · 开发环境", Host = "192.0.2.10", Username = "dev", Group = "开发环境" };
                var tab = window.CreateTab(profile);
                Render(root, 1440, 850, Path.Combine(directory, "terminal-empty.png"));
                tab.View.Append("\x1b[1;34mHarbor Shell\x1b[0m · WPF terminal visual fixture\r\n\r\n");
                tab.View.Append("\x1b[32mdev@ubuntu\x1b[0m:\x1b[34m~\x1b[0m$ uname -a\r\nLinux ubuntu 6.8.0-49-generic x86_64 GNU/Linux\r\n\r\n");
                tab.View.Append("\x1b[32mdev@ubuntu\x1b[0m:\x1b[34m~\x1b[0m$ ls -lah\r\n");
                tab.View.Append("total 36K\r\ndrwxr-xr-x  6 dev dev 4.0K Dec 11 09:20 \x1b[34mprojects/\x1b[0m\r\n-rw-r--r--  1 dev dev 1.2K Dec 11 09:20 README.md\r\ndrwxr-xr-x  4 dev dev 4.0K Dec 11 09:20 \x1b[34mlogs/\x1b[0m\r\n\r\n");
                tab.View.Append("\x1b[32mdev@ubuntu\x1b[0m:\x1b[34m~\x1b[0m$ echo '连接已就绪 · 中文输出正常 🚀'\r\n连接已就绪 · 中文输出正常 🚀\r\n\r\n\x1b[32mdev@ubuntu\x1b[0m:\x1b[34m~\x1b[0m$ ");
                Render(root, 1440, 850, Path.Combine(directory, "terminal.png"));
                if (!tab.View.FindNext("中文输出")) throw new Exception("Terminal search failed");
                if (tab.View.SelectedText() != "中文输出") throw new Exception("Terminal selection failed");
                tab.View.LightTheme = true;
                Render(root, 1100, 680, Path.Combine(directory, "terminal-light-compact.png"));
                var dialog = new SessionDialog(null!, profile);
                Render((FrameworkElement)dialog.Content, 564, 720, Path.Combine(directory, "connection-dialog.png"));
                // Check the actual layout coordinates for all labeled input controls.
                var edits = Descendants((DependencyObject)dialog.Content).OfType<TextBox>().ToArray();
                if (edits.Length != 6) throw new Exception("Connection form input count");
                var user = edits.Single(e => e.Text == "dev"); var port = edits.Single(e => e.Text == "22");
                var userPoint = user.TranslatePoint(new Point(), (UIElement)dialog.Content); var portPoint = port.TranslatePoint(new Point(), (UIElement)dialog.Content);
                if (userPoint.X + user.ActualWidth > portPoint.X || userPoint.Y != portPoint.Y) throw new Exception("Username and port overlap");
                // No window is shown and no desktop input is injected.
                Console.WriteLine("PASS WPF layout/render, terminal search/selection and connection form geometry");
            }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure != null) { Console.Error.WriteLine(failure); return 1; } return 0;
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) { var child = VisualTreeHelper.GetChild(node, i); yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
    private static void Render(FrameworkElement element, int width, int height, string file)
    {
        element.Measure(new Size(width, height)); element.Arrange(new Rect(0, 0, width, height)); element.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(element);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var output = File.Create(file); encoder.Save(output);
    }
}
