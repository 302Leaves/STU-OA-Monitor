using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace StuOaMonitor.Views;

public partial class MessagesView : UserControl
{
    public MessagesView()
    {
        InitializeComponent();
    }

    // 暴露给 MainWindow 的定时刷新 / 托盘逻辑使用
    public DataGrid Grid => ItemsGrid;
    public string Status
    {
        get => StatusText.Text;
        set => StatusText.Text = value;
    }

    private MainWindow? Host => Window.GetWindow(this) as MainWindow;

    private void OnTestNotification(object sender, RoutedEventArgs e)
        => Host?.HandleTestNotification();

    private void OnCheckNow(object sender, RoutedEventArgs e)
        => Host?.HandleCheckNow();

    /// <summary>
    /// 双击消息 的回调
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
        => Host?.HandleItemDoubleClick(sender, e);

    /// <summary>
    /// 对选中消息按下回车 的回调
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnItemPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ItemsGrid.SelectedItem != null)
        {
            e.Handled = true;        // 阻止 Enter 被 DataGrid 默认处理（移动选中行）
            Host?.HandleItemPreviewKeyDown(sender, e);
        }
    }

    /// <summary>
    /// 右键打开菜单
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnItemPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    => Host?.HandleItemPreviewMouseRightButtonDown(sender, e);

    /// <summary>
    /// 右键打开菜单
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnItemsGridContextMenuOpening(object sender, ContextMenuEventArgs e)
        => Host?.HandleContextMenuOpening(sender, e);

    /// <summary>
    /// 用浏览器打开消息链接
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnContextOpen(object sender, RoutedEventArgs e)
        => Host?.HandleContextOpen(sender, e);

    /// <summary>
    /// 复制消息链接
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnContextCopyUrl(object sender, RoutedEventArgs e)
        => Host?.HandleContextCopyUrl(sender, e);

    /// <summary>
    /// 复制消息标题
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnContextCopyTitle(object sender, RoutedEventArgs e)
        => Host?.HandleContextCopyTitle(sender, e);
}
