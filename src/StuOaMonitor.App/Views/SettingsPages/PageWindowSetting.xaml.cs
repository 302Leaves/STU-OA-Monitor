using Microsoft.Extensions.Logging;
using System.Windows;
using System.Windows.Controls;

namespace StuOaMonitor.Views;

public partial class PageWindowSetting : Page
{
    private readonly ILogger<PageWindowSetting> _logger;

    private MainWindow? _parent;

    /// <summary>
    /// 守卫：保证初始化阶段触发的 回调函数 被静默忽略
    /// </summary>
    private bool _isInitializing;

    public PageWindowSetting()
    {
        InitializeComponent();

        _logger = AppLog.GetLogger<PageWindowSetting>();

        InitLoad();

        Loaded += (_, _) =>
        {
            _parent = Window.GetWindow(this) as MainWindow;
        };
    }

    /// <summary>
    /// 初始化加载
    /// </summary>
    private void InitLoad()
    {
        _isInitializing = true;

        // 读取配置
        var cfg = Config.Load();
        var is_topmost = Config.GetBool(cfg, "window_topmost");
        var is_rememberbounds = Config.GetBool(cfg, "window_remember_bounds");
        var is_fixedsize = Config.GetBool(cfg, "window_fixed_size");

        // 初始化 UI
        ChkTopmost.IsChecked = is_topmost;
        ChkRememberBounds.IsChecked = is_rememberbounds;
        ChkFixedSize.IsChecked = is_fixedsize;

        _isInitializing = false;
    }

    /// <summary>
    /// 勾选框状态变化的回调
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;

        DoSave();
    }

    /// <summary>
    /// 保存函数
    /// </summary>
    private void DoSave()
    {
        if (_parent is null) return;   // 窗口未就绪（构造函数阶段）

        _logger.LogInformation("尝试应用窗口设置...");

        // IsChecked 属性是 bool?
        // 如果该值为 null，则当做 false，即当没有勾选
        _parent.ApplyWindowSettings(
            isTopmost: ChkTopmost.IsChecked ?? false,
            isRememberBounds: ChkRememberBounds.IsChecked ?? false,
            isFixedSize: ChkFixedSize.IsChecked ?? false);

        _logger.LogInformation("应用窗口设置完毕");
    }
}
