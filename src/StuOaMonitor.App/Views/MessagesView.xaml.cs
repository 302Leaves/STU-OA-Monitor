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

    //private void OnHideToTray(object sender, RoutedEventArgs e)
    //    => Window.GetWindow(this)?.Hide();

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
        => Host?.HandleItemDoubleClick(sender, e);
}
