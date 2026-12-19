using System.Diagnostics;        // Process.Start 打开链接
using System.Windows;            // RoutedEventArgs
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace StuOaMonitor.Views;

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();

        // 版本号从程序集读，避免手改
        var v = typeof(AboutView).Assembly.GetName().Version;
        if (v != null)
            VersionText.Text = $"版本 v{v.Major}.{v.Minor}.{v.Build}";

        // 关于页的图标选择清晰的ico显示
        var decoder = new IconBitmapDecoder(
            new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute),
            BitmapCreateOptions.None,
            BitmapCacheOption.OnLoad);
        // 优先选 >= 48 的最小帧；若没有，退回最大帧
        const int target = 48;
        var frame = decoder.Frames
            .Where(f => f.PixelWidth >= target)
            .OrderBy(f => f.PixelWidth)
            .FirstOrDefault()
            ?? decoder.Frames.OrderByDescending(f => f.PixelWidth).First();

        frame.Freeze();
        AppIcon.Source = frame;
    }

    /// <summary>
    /// 单击链接时的回调：用默认浏览器打开链接
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnLinkClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string url } &&
            Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }
    }
}
