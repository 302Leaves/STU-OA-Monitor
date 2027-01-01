using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace StuOaMonitor;

/// <summary>
/// GUI 层：全部界面、托盘交互、表格 UI 逻辑；不实现抓取/轮询业务。
/// 依赖外部传入 OaService 业务服务实例。
/// </summary>
public partial class MainWindow : HandyControl.Controls.Window
{
    // private readonly ILoggerFactory _factory; // 持有日志 factory ，暂时不需要

    private readonly ILogger<MainWindow> _logger;

    private readonly OaService _service;
    private readonly DesktopNotificationService _notification;
    private readonly TrayApp _tray;

    /// <summary>最早日期 字符串</summary>
    private string? _earliestDate;

    /// <summary>允许主窗口关闭的标志</summary>
    private volatile bool _allowClose;

    /// <summary>主窗口置顶的标志</summary>
    private bool _isTopmost;

    /// <summary>主窗口固定窗口大小的标志</summary>
    private bool _isFixedSize;

    /// <summary>主窗口记录窗口位置与大小的标志</summary>
    private bool _isRememberBounds;

    /// <summary>主窗口最大化的标志</summary>
    private bool _isMaximized;

    /// <summary>
    /// 窗口的位置大小信息，用于初始化窗口位置，以及退出时记录窗口信息
    /// </summary>
    private struct WindowsPosition
    {
        public static double Left;
        public static double Top;
        public static double Width;
        public static double Height;
    }

    public MainWindow(OaService service, ILoggerFactory factory)
    {
        InitializeComponent();
        // _factory = factory;
        _logger = factory.CreateLogger<MainWindow>();

        // 默认选中“消息”，会触发 OnNavSelectionChanged 设置可见性
        NavList.SelectedIndex = 0;

        _service = service;

        var cfg = Config.Load();
        _earliestDate = NormalizeDateString(Config.GetString(cfg, "earliest_date", ""));

        _isTopmost = Config.GetBool(cfg, "window_topmost", false);
        _isFixedSize = Config.GetBool(cfg, "window_fixed_size", false);
        _isRememberBounds = Config.GetBool(cfg, "window_remember_bounds", false);
        _isMaximized = Config.GetBool(cfg, "window_maximized", false);

        WindowsPosition.Left = Config.GetDouble(cfg, "window_left", 0);
        WindowsPosition.Top = Config.GetDouble(cfg, "window_top", 0);
        WindowsPosition.Width = Config.GetDouble(cfg, "window_width", 0);
        WindowsPosition.Height = Config.GetDouble(cfg, "window_height", 0);

        _notification = new DesktopNotificationService(factory.CreateLogger<DesktopNotificationService>());

        // Title = $"汕头大学 OA 通知汇总 {Version.Display}";

        // ★ 注入设置页依赖（必须在 _service / _earliestDate 赋值之后）
        SettingsPage.Initialize(_service, _earliestDate);

        // 将回调绑定到 UI Dispatcher —— 后台线程 → 主线程
        _service.OnNewItems = items =>
            MessagesPage.Dispatcher.BeginInvoke(new Action(() => HandleNewItems(items)));
        _service.OnStatusChanged = text =>
            MessagesPage.Dispatcher.BeginInvoke(new Action(() => MessagesPage.StatusText.Text = text));
        _service.OnItemsReady = _ =>
            MessagesPage.Dispatcher.BeginInvoke(new Action(RefreshGui));

        _tray = new TrayApp(
            tooltip: AppResources.AppDisplayName,
            onClick: () => MessagesPage.Dispatcher.BeginInvoke(new Action(ShowMainWindow)),
            onQuit: () => MessagesPage.Dispatcher.BeginInvoke(new Action(RequestQuit)),
            onMenuCheck: () => MessagesPage.Dispatcher.BeginInvoke(new Action(RequestCheck)),
            factory.CreateLogger<TrayApp>()
            );

        _notification.Backend = _tray;

        MessagesPage.StatusText.Text = $"就绪 · 范围：{GetRangeText()}";

        // 绑定窗口关闭事件
        this.Closing += MainWindow_Closing;

        // 在窗口初始化但尚未显示时触发
        // 用于设置窗口属性
        this.SourceInitialized += MainWindow_SourceInitialized;
    }

    /// <summary>
    /// 自定义 窗口关闭函数
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        var cfg = Config.Load();

        // 1. 判断窗口当前是否处于最大化状态
        if (this.WindowState == WindowState.Maximized)
        {
            // 如果最大化了，我们需要获取它"还原"时的真实尺寸和位置
            // RestoreBounds 会返回最大化之前的 Rectangle 结构
            var restoreRect = this.RestoreBounds;

            Config.SetDouble(cfg, "window_left", restoreRect.X);
            Config.SetDouble(cfg, "window_top", restoreRect.Y);
            Config.SetDouble(cfg, "window_width", restoreRect.Width);
            Config.SetDouble(cfg, "window_height", restoreRect.Height);

            // 额外记录一个状态，下次启动时依然是最大化
            Config.SetBool(cfg, "window_maximized", true);
        }
        else
        {
            // 2. 正常状态，直接读取当前的位置和大小
            Config.SetDouble(cfg, "window_left", this.Left);
            Config.SetDouble(cfg, "window_top", this.Top);
            Config.SetDouble(cfg, "window_width", this.Width);
            Config.SetDouble(cfg, "window_height", this.Height);

            Config.SetBool(cfg, "window_maximized", false);
        }

        // 3. 将数据写入本地文件
        Config.Save(cfg);
    }

    /// <summary>
    /// 根据配置设置主窗口的窗口属性
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        this.Topmost = _isTopmost;
        if (_isFixedSize) this.ResizeMode = ResizeMode.CanMinimize;
        else this.ResizeMode = ResizeMode.CanResize;

        // 当“记录窗口的位置与大小”，需要恢复到上次的
        if (_isRememberBounds)
        {
            // 不合法时，修改为最小值
            if (!IsValidWidth(WindowsPosition.Width)) WindowsPosition.Width = (double)this.GetValue(MinWidthProperty);
            if (!IsValidHeight(WindowsPosition.Height)) WindowsPosition.Height = (double)this.GetValue(MinHeightProperty);

            this.Width = WindowsPosition.Width;
            this.Height = WindowsPosition.Height;

            if (!IsValidPosition(
                    WindowsPosition.Left,
                    WindowsPosition.Top,
                    WindowsPosition.Width,
                    WindowsPosition.Height))
            {
                // 当位置非法时，回退为居中显示
                CenterWindow(WindowsPosition.Width, WindowsPosition.Height);
            }
            else
            {
                // 值合法
                this.Left = WindowsPosition.Left;
                this.Top = WindowsPosition.Top;
            }
        }
        else CenterWindow(
            (double)this.GetValue(WidthProperty),
            (double)this.GetValue(HeightProperty)); // 不用记录，则不用恢复，回退为居中显示

        if (_isMaximized) this.WindowState = WindowState.Maximized;
    }

    /// <summary>
    /// 居中显示窗口
    /// </summary>
    private void CenterWindow(double winW, double winH)
    {
        // this.WindowStartupLocation = WindowStartupLocation.Manual;

        // SystemParameters.WorkArea 返回的是主显示器的工作区（设备无关像素）
        Rect workArea = SystemParameters.WorkArea;

        this.Left = (workArea.Width - winW) / 2;
        this.Top = (workArea.Height - winH) / 2;
    }

    /// <summary>
    /// 校验保存的窗口位置是否合法且在当前屏幕可视范围内
    /// </summary>
    /// <param name="left"></param>
    /// <param name="top"></param>
    /// <param name="width"></param>
    /// <param name="height"></param>
    /// <returns></returns>
    private static bool IsValidPosition(double left, double top, double width, double height)
    {
        // 基础校验：位置不能为负数或 NaN
        if (double.IsNaN(left) || double.IsNaN(top) || left <= 0 || top <= 0)
            return false;

        // 获取当前屏幕的工作区域（排除了任务栏的区域）
        Rect workArea = SystemParameters.WorkArea;

        // 边界校验：
        // 1. 窗口的左上角不能完全超出屏幕右/下边界
        // 2. 窗口的右下角不能完全超出屏幕左/上边界
        // 只要满足以下条件，说明窗口至少有一部分是可见的

        bool isWithinHorizontal = (left < workArea.Right) && (left + width > workArea.Left);
        bool isWithinVertical = (top < workArea.Bottom) && (top + height > workArea.Top);

        return isWithinHorizontal && isWithinVertical;
    }

    /// <summary>
    /// 校验 width 是否合法且大于最小值
    /// </summary>
    /// <param name="width"></param>
    /// <returns></returns>
    private bool IsValidWidth(double width)
    {
        // 基础校验：宽高不能为负数或 NaN
        if (double.IsNaN(width) || width <= 0) return false;

        double xamlMinWidth = (double)this.GetValue(MinWidthProperty);
        return width > xamlMinWidth;
    }

    /// <summary>
    /// 校验 height 是否合法且大于最小值
    /// </summary>
    /// <param name="height"></param>
    /// <returns></returns>
    private bool IsValidHeight(double height)
    {
        // 基础校验：宽高不能为负数或 NaN
        if (double.IsNaN(height) || height <= 0) return false;

        double xamlMinHeight = (double)this.GetValue(MinHeightProperty);
        return height > xamlMinHeight;
    }

    // ---------- 日期 / 范围工具 ----------
    /// <summary>
    /// 标准化日期字符串
    /// </summary>
    /// <param name="raw">待处理日期字符</param>
    /// <returns></returns>
    private static string? NormalizeDateString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        // 把各种奇葩破折号替换为 ASCII '-'
        var text = raw
            .Replace('\u2011', '-')
            .Replace('\u2013', '-')
            .Replace('\u2014', '-')
            .Replace('\u2212', '-');
        return DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("yyyy-MM-dd")
            : null;
    }

    /// <summary>
    /// 获取时间范围，用于 GUI 窗口状态栏的显示
    /// </summary>
    /// <returns></returns>
    private string GetRangeText()
        => string.IsNullOrEmpty(_earliestDate)
            ? $"最近 {_service.Days} 天"
            : $"{_earliestDate} 起";

    // ---------- UI 刷新 ----------
    /// <summary>
    /// 刷新 GUI 窗口
    /// </summary>
    private void RefreshGui()
    {
        var items = _service.LatestItems;
        MessagesPage.ItemsGrid.ItemsSource = items.ToList();   // 复制以避免潜在并发修改
        MessagesPage.StatusText.Text =
            $"最近更新 {DateTime.Now:HH:mm:ss} · 共 {items.Count} 条 · 范围：{GetRangeText()}";
    }

    /// <summary>
    /// 处理新消息
    /// </summary>
    /// <param name="newItems"></param>
    private void HandleNewItems(List<OaItem> newItems)
    {
        RefreshGui();
        _notification.NotifyNewOaItems(newItems);
    }

    /// <summary>
    /// 托盘单击的回调：显示主窗口
    /// </summary>
    public void ShowMainWindow()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    /// <summary>
    /// 「立即检查」操作的唯一入口
    /// 防止并发重入，保证同一时刻只有一个检查任务在跑。
    /// </summary>
    private void RequestCheck()
    {
        // UI 层不再管防重入，全部交给 OaService 的门控
        _ = Task.Run(async () =>
        {
            try { await _service.RequestCheckAsync().ConfigureAwait(false); }
            catch (Exception e) { _logger.LogError(e, "check 异常"); }
        });
    }

    /// <summary>
    /// 托盘退出的回调：退出程序
    /// </summary>
    private void RequestQuit()
    {
        _service.Stop();
        _allowClose = true;
        try { _tray.Dispose(); } catch { }
        Application.Current.Shutdown();
    }

    /// <summary>
    /// 主窗口关闭 按钮 的回调：隐藏到托盘
    /// </summary>
    /// <param name="e"></param>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();          // 关闭 → 隐藏到托盘
            return;
        }
        base.OnClosing(e);
    }

    // ---------- 工具栏按钮 ----------

    /// <summary>
    /// 发送测试消息（供 MessagesView 转调）
    /// </summary>
    public void HandleTestNotification()
    {
        var ok = _notification.NotifyTest();
        MessagesPage.Status = ok
            ? $"已发送测试通知 · {DateTime.Now:HH:mm:ss}"
            : "测试通知发送失败（托盘未就绪或系统通知被关闭）";

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            RefreshGui();
        };
        timer.Start();
    }

    /// <summary>
    /// 立即检查 按钮 的回调
    /// </summary>
    public void HandleCheckNow() => RequestCheck();

    /// <summary>
    /// 设置界面的 回调：保存新的爬取范围到配置文件，并重新检查消息。
    /// 日期与天数互斥：<paramref name="newEarliestDate"/> 为空（null）时按 <paramref name="days"/> 天回退。
    /// </summary>
    /// <param name="newEarliestDate">新的最早日期（yyyy-MM-dd）；null 表示按天数</param>
    /// <param name="days">抓取最近多少天；日期模式下不生效但会保留</param>
    public void ApplySettings(string? newEarliestDate, int days, int interval)
    {
        // 兜底
        if (days < 1) days = 1;
        if (interval < 1) interval = 1;

        // 同步更新业务服务的抓取边界，让"立即检查"用新值
        // 避免检查使用旧值，导致配置不即时生效
        _service.EarliestDate = newEarliestDate;
        _service.Days = days;
        _service.Interval = interval;

        // 同步更新本地字段（用于状态栏 GetRangeText 显示）
        _earliestDate = newEarliestDate;
        var cfg = Config.Load();
        Config.SetString(cfg, "earliest_date", newEarliestDate ?? "");
        Config.SetInt(cfg, "days", days);
        Config.SetInt(cfg, "check_interval_minutes", interval);
        Config.Save(cfg);

        _logger.LogInformation("设置保存成功：{Range}", GetRangeText());
        MessagesPage.StatusText.Text = $"设置已保存（{GetRangeText()}），正在重新检查……";
        RequestCheck();
    }

    /// <summary>
    /// 设置界面的 回调
    /// </summary>
    /// <param name="isTopmost"></param>
    /// <param name="isRememberBounds"></param>
    /// <param name="isFixedSize"></param>
    public void ApplyWindowSettings(bool isTopmost, bool isRememberBounds, bool isFixedSize)
    {
        _isTopmost = isTopmost;
        _isRememberBounds = isRememberBounds;
        _isFixedSize = isFixedSize;

        // 保存到配置
        var cfg = Config.Load();
        Config.SetBool(cfg, "window_topmost", isTopmost);
        Config.SetBool(cfg, "window_remember_bounds", isRememberBounds);
        Config.SetBool(cfg, "window_fixed_size", isFixedSize);
        Config.Save(cfg);

        // 应用到窗口
        this.Topmost = isTopmost;
        if (_isFixedSize) this.ResizeMode = ResizeMode.CanMinimize;
        else this.ResizeMode = ResizeMode.CanResize;
    }

    /// <summary>
    /// 主窗口展示页面变化
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnNavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NavList.SelectedItem is not ListBoxItem item) return;

        var tag = item.Tag as string;

        MessagesPage.Visibility = tag == "messages" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = tag == "settings" ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = tag == "about" ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- 表格交互 ----------
    /// <summary>
    /// 主窗口表格双击的回调：当双击标题时，用默认浏览器打开通知的网页链接
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    public void HandleItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // 只响应左键双击；右键双击不触发打开
        if (e.ChangedButton != MouseButton.Left) return;

        // ── 1. 找 DataGridCell（Visual 树里向上）
        DependencyObject? src = e.OriginalSource as DependencyObject;
        DataGridCell? cell = null;
        while (src != null)
        {
            if (src is DataGridCell c) { cell = c; break; }
            src = (src is Visual || src is System.Windows.Media.Media3D.Visual3D)
                ? VisualTreeHelper.GetParent(src)
                : LogicalTreeHelper.GetParent(src);
        }
        if (cell == null) return;

        // ── 2. 只处理「标题」列（DisplayIndex == 0）
        if (cell.Column.DisplayIndex != 0) return;

        // ── 3. 找 DataGridRow → 取 Item
        DependencyObject? cur = cell;
        DataGridRow? row = null;
        while (cur != null)
        {
            if (cur is DataGridRow r) { row = r; break; }
            cur = VisualTreeHelper.GetParent(cur);
        }
        if (row?.Item is not OaItem item) return;

        // ── 4. 打开链接
        OpenItem(item);
    }

    /// <summary>
    /// 主窗口表格按下回车：打开当前选中的消息
    /// </summary>
    public void HandleItemPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (MessagesPage.ItemsGrid.SelectedItem is not OaItem item) return;

        e.Handled = true;   // 阻止 DataGrid 默认的 Enter → 选中行下移
        OpenItem(item);
    }

    /// <summary>
    /// 用默认浏览器打开一条 OA 消息的链接
    /// </summary>
    private void OpenItem(OaItem item)
    {
        if (string.IsNullOrEmpty(item.Url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(item.Url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "打开链接失败");
        }
    }

    /// <summary>
    /// 表格右键按下：选中鼠标所在的行，确保右键菜单操作正确的项
    /// </summary>
    public void HandleItemPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        DependencyObject? src = e.OriginalSource as DependencyObject;
        DataGridRow? row = null;
        while (src != null)
        {
            if (src is DataGridRow r) { row = r; break; }
            src = (src is Visual || src is System.Windows.Media.Media3D.Visual3D)
                ? VisualTreeHelper.GetParent(src)
                : LogicalTreeHelper.GetParent(src);
        }
        if (row != null)
        {
            row.IsSelected = true;
            MessagesPage.ItemsGrid.SelectedItem = row.Item;
        }
    }

    /// <summary>
    /// 上下文菜单即将打开：没有选中项时不显示（右键空白区域且无选中行）
    /// </summary>
    public void HandleContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (MessagesPage.ItemsGrid.SelectedItem is not OaItem)
            e.Handled = true;
    }

    /// <summary>
    /// 右键菜单：用默认浏览器打开
    /// </summary>
    public void HandleContextOpen(object sender, RoutedEventArgs e)
    {
        if (MessagesPage.ItemsGrid.SelectedItem is OaItem item)
            OpenItem(item);
    }

    /// <summary>
    /// 右键菜单：复制网页链接
    /// </summary>
    public void HandleContextCopyUrl(object sender, RoutedEventArgs e)
    {
        if (MessagesPage.ItemsGrid.SelectedItem is not OaItem item) return;
        if (string.IsNullOrEmpty(item.Url)) return;
        try { Clipboard.SetText(item.Url); }
        catch (Exception ex) { _logger.LogWarning(ex, "复制链接失败"); }
    }

    /// <summary>
    /// 右键菜单：复制标题
    /// </summary>
    public void HandleContextCopyTitle(object sender, RoutedEventArgs e)
    {
        if (MessagesPage.ItemsGrid.SelectedItem is not OaItem item) return;
        if (string.IsNullOrEmpty(item.Title)) return;
        try { Clipboard.SetText(item.Title); }
        catch (Exception ex) { _logger.LogWarning(ex, "复制标题失败"); }
    }
}
