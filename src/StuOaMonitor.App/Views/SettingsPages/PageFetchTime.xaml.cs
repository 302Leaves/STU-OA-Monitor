using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace StuOaMonitor.Views;

/// <summary>
/// 「爬取」设置页：「最近若干天」与「最早日期起」两种互斥的爬取范围。
/// <list type="bullet">
///   <item>按天数：勾选「爬取最近」，输入自然数天数；配置里 earliest_date 置空、写出 days。</item>
///   <item>按日期：勾选「爬取最早日期起」，选一个不晚于今天的日期；配置里写出 earliest_date，days 保留备用。</item>
///   <item>检查间隔：滑动条 1..60 分钟，拖动结束或失焦时写入 check_interval_minutes。</item>
/// </list>
/// 二者始终恰好有一个生效：勾选一个会自动取消另一个，且不允许取消唯一被勾选的项。
/// 生效状态用 earliest_date 是否为空表示（空 = 按天数），与 <see cref="OaFetcher"/> 的回退规则一致，
/// 因此不需要再额外存一个「模式」配置项。
/// </summary>
public partial class PageFetchTime : Page
{
    private readonly ILogger<PageFetchTime> _logger;

    private MainWindow? _parent;

    private readonly OaService _service;

    /// <summary>当前生效的最早日期（yyyy-MM-dd）；为 null 表示当前按天数生效。</summary>
    private string? _currentDate;

    /// <summary>当前生效的天数；切到日期模式后仍保留，切回来时直接复用。</summary>
    private int _currentDays;

    /// <summary>当前生效的检查间隔（分钟）。</summary>
    private int _currentInterval;

    /// <summary>
    /// 正在由代码改写控件时为 true。
    /// Checked / Unchecked、SelectedDateChanged、ValueChanged 都会因代码赋值而触发，
    /// 用它避免递归回调，也避免把程序化同步误当成用户操作写盘。
    /// </summary>
    private bool _syncing;

    private static readonly Brush ErrorBorderBrush =
        new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));

    public PageFetchTime(OaService service, string? initialDate)
    {
        InitializeComponent();

        _logger = AppLog.GetLogger<PageFetchTime>();
        _service = service;

        // 日期为空 = 按天数；天数取自业务服务（App 启动时已按「命令行 > 配置文件」初始化好）
        _currentDate = NormalizeDate(initialDate);
        _currentDays = Math.Max(1, _service.Days);

        _currentInterval = Math.Max(1, _service.Interval);

        // 滑动条范围可在 XAML 里改；这里绑定 DragCompleted 以在拖动结束时保存
        IntervalSlider.AddHandler(
            Thumb.DragCompletedEvent,
            new DragCompletedEventHandler(OnIntervalDragCompleted));

        // 最早日期不能晚于今天：DatePicker 的日历与手动输入都不允许超过 DisplayDateEnd
        DateInput.DisplayDateEnd = DateTime.Today;

        // 只接受纯数字粘贴，配合 PreviewTextInput 让天数输入框只收自然数
        DataObject.AddPastingHandler(DaysInput, OnDaysInputPasting);

        // 用生效值初始化界面；此时 _parent 仍为 null，即使触发事件也不会写盘
        ApplyStateToUi();

        Loaded += (_, _) =>
        {
            _parent = Window.GetWindow(this) as MainWindow;

            // 程序可能跨天运行，每次页面显示时把可选上限刷新成「今天」
            _syncing = true;
            try { DateInput.DisplayDateEnd = DateTime.Today; }
            finally { _syncing = false; }

            // 焦点落到当前生效模式对应的输入控件上
            if (DaysCheck.IsChecked == true) DaysInput.Focus();
            else DateInput.Focus();
        };
        PreviewKeyDown += (_, e) =>
        {
            // 只在「天数」输入框里按回车立即保存；
            // DatePicker 里的回车要留给它自己提交日期文本，不能在这里吞掉
            if (e.Key != Key.Return || !DaysInput.IsKeyboardFocusWithin) return;
            DoSave();
            e.Handled = true;
        };
        Unloaded += (_, _) =>
        {
            DoSave();
            SaveInterval();   // 若用户拖完没离开滑动条就关窗，兜底保存
        };
    }

    /// <summary>
    /// 冻结静态共享的错误边框画刷，使其变为不可变。
    /// 冻结后该画刷可被所有 <see cref="PageFetchTime"/> 实例安全共享，
    /// 且 WPF 渲染时无需为其做克隆与变更跟踪；若误改其属性将抛出
    /// <see cref="InvalidOperationException"/>，起到防御作用。
    /// </summary>
    static PageFetchTime()
    {
        ErrorBorderBrush.Freeze();
    }

    // ---------- 模式勾选（互斥） ----------

    /// <summary>
    /// 「爬取最近」勾选状态变化：勾选即切换到按天数模式。
    /// </summary>
    private void OnDaysCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;

        if (DaysCheck.IsChecked != true)
        {
            // 互斥且必须选中一个：不允许取消唯一被勾选的模式，立即恢复勾选
            _syncing = true;
            try { DaysCheck.IsChecked = true; }
            finally { _syncing = false; }
            return;
        }

        // 切换界面互斥状态；「日期」一侧的取消由 SetMode 统一处理
        SetMode(isDaysMode: true);

        // 天数框里可能残留上次校验失败、未提交的文本：切回天数模式时回退到生效值
        if (!TryParseDays(DaysInput.Text, out _))
            DaysInput.Text = _currentDays.ToString(CultureInfo.InvariantCulture);

        DoSave();
    }

    /// <summary>
    /// 「爬取最早日期起」勾选状态变化：勾选即切换到按日期模式。
    /// </summary>
    private void OnDateCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;

        if (DateCheck.IsChecked != true)
        {
            // 互斥且必须选中一个：不允许取消唯一被勾选的模式，立即恢复勾选
            _syncing = true;
            try { DateCheck.IsChecked = true; }
            finally { _syncing = false; }
            return;
        }

        SetMode(isDaysMode: false);
        DoSave();
    }

    /// <summary>
    /// 日期选择变化：仅在日期模式且确实选了日期时立即保存。
    /// </summary>
    private void OnDateSelectedChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _parent is null) return;
        if (DateCheck.IsChecked != true) return;

        if (DateInput.SelectedDate is null)
        {
            // 日期模式下必须始终有一个日期：被清空时回退到当前生效日期
            _syncing = true;
            try { DateInput.SelectedDate = ParseDate(_currentDate); }
            finally { _syncing = false; }
            return;
        }

        DoSave();
    }

    // ---------- 天数输入 ----------

    /// <summary>
    /// 键盘输入过滤：只放行半角数字，字母、符号、中文等一律丢弃。
    /// </summary>
    private void OnDaysInputPreviewTextInput(object sender, TextCompositionEventArgs e)
        => e.Handled = !IsAllDigits(e.Text);

    /// <summary>
    /// 粘贴过滤：只接受纯数字内容，其它内容取消本次粘贴。
    /// </summary>
    private static void OnDaysInputPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.SourceDataObject.GetDataPresent(DataFormats.UnicodeText, true)
            && e.SourceDataObject.GetData(DataFormats.UnicodeText) is string text
            && IsAllDigits(text))
            return;

        e.CancelCommand();
    }

    /// <summary>
    /// 天数输入框失焦：按当前模式保存（失焦只可能发生在天数模式下）。
    /// </summary>
    private void OnDaysInputLostFocus(object sender, RoutedEventArgs e)
    {
        if (DaysCheck.IsChecked == true) DoSave();
    }

    /// <summary>
    /// 检查间隔变化的回调
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnIntervalChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing) return;
        UpdateIntervalDisplay();
    }

    /// <summary>
    /// 滑动条失焦：键盘方向键调整后离开时写盘。
    /// </summary>
    private void OnIntervalLostFocus(object sender, RoutedEventArgs e)
        => SaveInterval();

    /// <summary>
    /// 更新检查间隔中的文字显示
    /// </summary>
    private void UpdateIntervalDisplay()
    {
        if (IntervalValueText is null) return;
        var value = (int)Math.Round(IntervalSlider.Value);
        IntervalValueText.Text = $"{value} 分钟";
    }

    /// <summary>
    /// 检查间隔滑动条结束拖拽的回调：
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void OnIntervalDragCompleted(object sender, DragCompletedEventArgs e)
    {
        // if (_syncing) return;
        SaveInterval();
    }

    /// <summary>
    /// 保存滑动条当前值；值未变化或非法时不写盘。
    /// </summary>
    private void SaveInterval()
    {
        var value = (int)Math.Round(IntervalSlider.Value);

        if (value < IntervalSlider.Minimum || value > IntervalSlider.Maximum)
        {
            _logger.LogDebug("检查间隔输入非法（{Value}），未保存", IntervalSlider.Value);
            ShowError($"检查间隔必须在 {(int)IntervalSlider.Minimum} 到 {(int)IntervalSlider.Maximum} 分钟之间");
            return;
        }

        if (value == _currentInterval) return;

        ClearError();
        Commit(_currentDate, _currentDays, value);
    }

    // ---------- 保存 ----------

    /// <summary>
    /// 按当前勾选的模式保存设置：天数模式写 days（earliest_date 置空），日期模式写 earliest_date。
    /// </summary>
    private void DoSave()
    {
        if (_parent is null || _syncing)
        {
            _logger.LogDebug("保存被跳过：{Reason}", _parent is null ? "窗口未就绪" : "正在程序化同步");
            return;
        }

        if (DaysCheck.IsChecked == true) SaveDaysMode();
        else if (DateCheck.IsChecked == true) SaveDateMode();
        // 两个都没勾选属于异常状态：不写盘，避免覆盖已有配置
    }

    /// <summary>
    /// 保存「最近 N 天」：输入非法时只在界面提示，不改动配置。
    /// </summary>
    private void SaveDaysMode()
    {
        if (!TryParseDays(DaysInput.Text, out var days))
        {
            _logger.LogDebug("天数输入非法（{Text}），未保存", DaysInput.Text);
            ShowError("天数必须是大于 0 的整数，例如 3", DaysInput);
            return;
        }

        // 规范化显示：例如把 "007" 显示成 "7"
        var canonical = days.ToString(CultureInfo.InvariantCulture);
        if ((DaysInput.Text ?? "").Trim() != canonical)
            DaysInput.Text = canonical;

        ClearError();
        Commit(newDate: null, newDays: days, newInterval: _currentInterval);   // earliest_date 置空 = 按天数
    }

    /// <summary>
    /// 保存「最早日期起」：可选日期上限已由 DisplayDateEnd 限制到今天。
    /// </summary>
    private void SaveDateMode()
    {
        // 日期模式下 SelectedDate 不应为空；万一被清空，回退到当前生效日期
        var selected = (DateInput.SelectedDate ?? ParseDate(_currentDate) ?? DateTime.Today).Date;

        // 与旧版 TextBox 的校验保持一致：最早日期不能晚于今天
        // （日历里的选择已由 DisplayDateEnd 挡住，这里兜住手动输入的文本）
        if (selected > DateTime.Today)
        {
            _logger.LogDebug("最早日期输入晚于今天（{Text}），未保存", DateInput.Text);
            ShowError("最早日期不能晚于今天", DateInput);
            return;
        }

        ClearError();
        Commit(
            newDate: selected.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            newDays: _currentDays,  // 天数保留，切回天数模式时复用
            newInterval: _currentInterval);
    }

    /// <summary>
    /// 写入配置并同步内存中的生效状态。
    /// </summary>
    /// <param name="newDate">最早日期；null 表示按天数生效</param>
    /// <param name="newDays">天数；日期模式下不生效但会保留</param>
    private void Commit(string? newDate, int newDays, int newInterval)
    {
        if (_parent is null) return;   // 窗口未就绪（构造函数阶段）

        // 三项都与当前生效值一致时不做无谓写盘
        if (newDate == _currentDate
            && newDays == _currentDays
            && newInterval == _currentInterval)
        {
            RefreshHint();
            return;
        }

        try
        {
            _parent.ApplySettings(newDate, newDays, newInterval);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "无法写入配置文件");

            // 写盘失败：界面回退到仍然生效的状态，避免显示与配置不一致
            ApplyStateToUi();
            ShowError($"无法写入配置文件：{ex.Message}");
            return;
        }

        _logger.LogInformation(
            "爬取设置已保存：earliest_date={EarliestDate}, days={Days}, interval={Interval}",
            string.IsNullOrEmpty(newDate) ? "(空)" : newDate,
            newDays,
            newInterval);
        _currentDate = newDate;
        _currentDays = newDays;
        _currentInterval = newInterval;
        RefreshHint();
    }

    // ---------- 界面同步 ----------

    /// <summary>
    /// 只切换界面上的互斥状态（勾选框 / 输入框可用性），不写配置。
    /// </summary>
    /// <param name="isDaysMode">true = 按天数；false = 按日期</param>
    private void SetMode(bool isDaysMode)
    {
        _syncing = true;
        try
        {
            DaysCheck.IsChecked = isDaysMode;
            DateCheck.IsChecked = !isDaysMode;
            DaysInput.IsEnabled = isDaysMode;
            DateInput.IsEnabled = !isDaysMode;

            // 日期模式必须有一个合法日期：没有选过就默认今天
            if (!isDaysMode && DateInput.SelectedDate is null)
                DateInput.SelectedDate = DateTime.Today;
        }
        finally { _syncing = false; }
    }

    /// <summary>
    /// 把当前生效状态回填到界面（不触发保存）。
    /// </summary>
    private void ApplyStateToUi()
    {
        _syncing = true;
        try
        {
            var isDaysMode = _currentDate is null;

            DaysCheck.IsChecked = isDaysMode;
            DateCheck.IsChecked = !isDaysMode;
            DaysInput.IsEnabled = isDaysMode;
            DateInput.IsEnabled = !isDaysMode;

            DaysInput.Text = _currentDays.ToString(CultureInfo.InvariantCulture);
            DateInput.SelectedDate = isDaysMode ? null : ParseDate(_currentDate);

            IntervalSlider.Value = _currentInterval;
            IntervalValueText.Text = $"{_currentInterval} 分钟";
        }
        finally { _syncing = false; }

        ClearError();
        RefreshHint();
    }

    /// <summary>
    /// 刷新底部说明：展示当前生效的爬取范围。
    /// </summary>
    private void RefreshHint()
    {
        HintText.Text = _currentDate is null
            ? $"当前生效：最近 {_currentDays} 天，每 {_currentInterval} 分钟检查一次"
            : $"当前生效：{_currentDate} 起，每 {_currentInterval} 分钟检查一次";
    }

    // ---------- 提示 ----------

    /// <summary>
    /// 显示错误文本，并把出错的输入控件边框标红。
    /// </summary>
    /// <param name="message">错误提示</param>
    /// <param name="target">需要标红的控件；null 表示不标红任何控件</param>
    private void ShowError(string message, Control? target = null)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
        if (target != null) target.BorderBrush = ErrorBorderBrush;
    }

    /// <summary>
    /// 清除错误文本与标红边框。
    /// </summary>
    private void ClearError()
    {
        ErrorText.Text = "";
        ErrorText.Visibility = Visibility.Collapsed;
        // 回到隐式样式里的 #D1D5DB
        DaysInput.ClearValue(Control.BorderBrushProperty);
        DateInput.ClearValue(Control.BorderBrushProperty);
    }

    // ---------- 解析工具 ----------

    /// <summary>
    /// 解析天数：只接受不带符号、不带空白的十进制整数，且必须大于 0。
    /// </summary>
    private static bool TryParseDays(string? text, out int days)
        => int.TryParse((text ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out days)
           && days >= 1;

    /// <summary>
    /// 判断字符串是否全部为半角数字（空串视为不合法）。
    /// </summary>
    private static bool IsAllDigits(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;

        foreach (var ch in text)
        {
            if (ch < '0' || ch > '9') return false;
        }
        return true;
    }

    /// <summary>
    /// 把配置里的日期字符串规范化成 yyyy-MM-dd。
    /// 各种破折号统一成 ASCII '-'；无法解析时返回 null（按天数处理）。
    /// </summary>
    private string? NormalizeDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var text = raw.Replace('\u2011', '-').Replace('\u2013', '-')
                      .Replace('\u2014', '-').Replace('\u2212', '-').Trim();

        if (DateTime.TryParseExact(text, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        _logger.LogWarning("配置项 earliest_date 无法解析（{Raw}），已回退为按天数模式", raw);
        return null;
    }

    /// <summary>
    /// 把 yyyy-MM-dd 字符串解析为日期；失败返回 null。
    /// </summary>
    private static DateTime? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        return DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.Date
            : null;
    }
}
