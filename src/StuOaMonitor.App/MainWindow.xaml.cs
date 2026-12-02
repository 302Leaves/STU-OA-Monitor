using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;

namespace StuOaMonitor;

/// <summary>
/// GUI 层：全部界面、托盘交互、表格 UI 逻辑；不实现抓取/轮询业务。
/// 依赖外部传入 OaService 业务服务实例。
/// </summary>
public partial class MainWindow : Window
{
    // private readonly ILoggerFactory _factory; // 持有日志 factory ，暂时不需要

    private readonly ILogger<MainWindow> _logger;

    private readonly OaService _service;
    private readonly DesktopNotificationService _notification;
    private readonly TrayApp _tray;
    private SettingsWindow? _settingsWindow;

    /// <summary>最早日期 字符串</summary>
    private string? _earliestDate;

    /// <summary>允许主窗口关闭的标志</summary>
    private volatile bool _allowClose;

    public MainWindow(OaService service, ILoggerFactory factory)
    {
        InitializeComponent();
        // _factory = factory;
        _logger = factory.CreateLogger<MainWindow>();  // 用实例字段，删掉静态字段

        _service = service;

        var cfg = Config.Load();
        _earliestDate = NormalizeDateString(Config.GetString(cfg, "earliest_date", ""));

        _notification = new DesktopNotificationService(factory.CreateLogger<DesktopNotificationService>());

        Title = $"汕头大学 OA 通知汇总 {Version.Display}";

        // 将回调绑定到 UI Dispatcher —— 后台线程 → 主线程
        _service.OnNewItems = items =>
            Dispatcher.BeginInvoke(new Action(() => HandleNewItems(items)));
        _service.OnStatusChanged = text =>
            Dispatcher.BeginInvoke(new Action(() => StatusText.Text = text));
        _service.OnItemsReady = _ =>
            Dispatcher.BeginInvoke(new Action(RefreshGui));

        _tray = new TrayApp(
            tooltip: "OA 通知监控",
            onClick: () => Dispatcher.BeginInvoke(new Action(ShowMainWindow)),
            onQuit: () => Dispatcher.BeginInvoke(new Action(RequestQuit)),
            onMenuCheck: () => Dispatcher.BeginInvoke(new Action(RequestCheck)),
            factory.CreateLogger<TrayApp>()
            );

        _notification.Backend = _tray;

        StatusText.Text = $"就绪 · 范围：{GetRangeText()}";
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
        ItemsGrid.ItemsSource = items.ToList();   // 复制以避免潜在并发修改
        StatusText.Text =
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
    private void ShowMainWindow()
    {
        Show();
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
            catch (Exception e) { _logger.LogError($"check 异常: {e.Message}"); }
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
    /// 发送测试通知 按钮 的回调
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnTestNotification(object sender, RoutedEventArgs e)
    {
        var ok = _notification.NotifyTest();
        StatusText.Text = ok
            ? $"已发送测试通知 · {DateTime.Now:HH:mm:ss}"
            : "测试通知发送失败（托盘未就绪或系统通知被关闭）";

        // 2500ms 后自动恢复稳态状态栏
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
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnCheckNow(object sender, RoutedEventArgs e) => RequestCheck();

    /// <summary>
    /// 隐藏到托盘 按钮 的回调
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnHideToTray(object sender, RoutedEventArgs e) => Hide();

    /// <summary>
    /// 打开设置 的回调
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        if (_settingsWindow != null && _settingsWindow.IsLoaded)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(this, _service, _earliestDate)
        {
            Owner = this,
        };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.ShowDialog();
    }

    /// <summary>由 SettingsWindow 回调：保存新配置到配置文件中，并重新检查消息。</summary>
    public void ApplySettings(string? newEarliestDate)
    {
        // 同步更新业务服务的抓取边界，让"立即检查"用新值
        // 避免检查使用旧值，导致配置不即时生效
        _service.EarliestDate = newEarliestDate;

        // 同步更新本地字段（用于状态栏 GetRangeText 显示）
        _earliestDate = newEarliestDate;
        var cfg = Config.Load();
        Config.SetString(cfg, "earliest_date", newEarliestDate ?? "");
        Config.Save(cfg);

        _logger.LogInformation("设置保存成功");
        StatusText.Text = $"设置已保存（{GetRangeText()}），正在重新检查……";
        RequestCheck();
    }

    // ---------- 表格交互 ----------
    /// <summary>
    /// 主窗口表格双击的回调：当双击标题时，用默认浏览器打开通知的网页链接
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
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

        // ── 3. 找 DataGridRow → 取 Item（比 SelectedItem 可靠）
        DependencyObject? cur = cell;
        DataGridRow? row = null;
        while (cur != null)
        {
            if (cur is DataGridRow r) { row = r; break; }
            cur = VisualTreeHelper.GetParent(cur);
        }

        if (row?.Item is not OaItem item || string.IsNullOrEmpty(item.Url)) return;

        // ── 4. 打开链接
        try
        {
            Process.Start(new ProcessStartInfo(item.Url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.LogWarning($"打开链接失败: {ex.Message}");
        }
    }
}