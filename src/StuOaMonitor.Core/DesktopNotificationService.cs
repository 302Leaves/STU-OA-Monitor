using Microsoft.Extensions.Logging;

namespace StuOaMonitor;

/// <summary>数据模型：OA 通知条目</summary>
public class OaItem
{
    /// <summary>
    /// 日期
    /// </summary>
    public string? Date { get; set; }

    /// <summary>
    /// 标题
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// 网页链接
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// 发布部门
    /// </summary>
    public string? Department { get; set; }
}

/// <summary>通知后端协议</summary>
public interface INotificationBackend
{
    bool ShowBalloon(string title, string message);
}

/// <summary>
/// 桌面通知统一服务，上层业务/GUI 只调用本类。
/// 底部通过后端隔离（托盘 / WinRT Toast / mock 空实现）。
/// </summary>
public class DesktopNotificationService
{
    /// <summary>
    /// 通知标题最大长度
    /// </summary>
    public const int MaxTitle = 63;

    /// <summary>
    /// 通知正文最大长度
    /// </summary>
    public const int MaxBody = 255;

    private readonly ILogger<DesktopNotificationService> _logger;

    /// <summary>
    /// 后端
    /// </summary>
    private INotificationBackend? _backend;

    public DesktopNotificationService(ILogger<DesktopNotificationService> logger)
    {
        _logger = logger;
    }

    public INotificationBackend? Backend
    {
        get => _backend;
        set
        {
            _backend = value;
            _logger.LogDebug(value == null
                ? "通知后端已置为 None，通知将被禁用"
                : "通知后端已设置完毕");
        }
    }

    public bool IsAvailable => _backend != null;

    /// <summary>
    /// 发送系统通知
    /// </summary>
    /// <param name="title"></param>
    /// <param name="message"></param>
    /// <returns></returns>
    public bool Show(string title, string message)
    {
        if (!IsAvailable)
        {
            _logger.LogDebug("通知后端未就绪，跳过通知");
            return false;
        }

        var rawTitle = title ?? "";
        var rawMsg = message ?? "";
        var safeTitle = rawTitle.Trim();
        var safeMsg = rawMsg.Trim();
        if (safeTitle.Length > MaxTitle) safeTitle = safeTitle[..MaxTitle];
        if (safeMsg.Length > MaxBody) safeMsg = safeMsg[..MaxBody];

        if (rawTitle.Length > MaxTitle)
            _logger.LogDebug("通知标题被截断，原始长度{Length}，截断至{MaxTitle}字符", rawTitle.Length, MaxTitle);
        if (rawMsg.Length > MaxBody)
            _logger.LogDebug("通知内容被截断，原始长度{Length}，截断至{MaxBody}字符", rawMsg.Length, MaxBody);

        try
        {
            var ok = _backend!.ShowBalloon(safeTitle, safeMsg);
            if (ok) _logger.LogInformation("桌面通知已发送。标题：{Title}；内容：{Msg}", safeTitle, safeMsg);
            else _logger.LogWarning("桌面通知底层调用返回失败，标题：{Title}", safeTitle);
            return ok;
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "发送桌面通知发生异常");
            return false;
        }
    }

    /// <summary>
    /// 新消息通知
    /// 整合消息后，调用 Show 函数发送系统通知
    /// </summary>
    /// <param name="items"></param>
    /// <returns></returns>
    public bool NotifyNewOaItems(List<OaItem> items)
    {
        if (items == null || items.Count == 0)
        {
            _logger.LogDebug("notify_new_oa_items 函数传入空条目列表,不弹出通知");
            return false;
        }
        const string title = "OA 新通知";
        var body = items.Count == 1
            ? (items[0].Title ?? "")
            : $"{(items[0].Title ?? "")} 等 {items.Count} 条";
        _logger.LogDebug("准备触发OA新通知，共{Count}条", items.Count);
        return Show(title, body);
    }

    /// <summary>
    /// 调用 Show 发送测试的系统通知
    /// </summary>
    /// <returns></returns>
    public bool NotifyTest()
    {
        _logger.LogDebug("触发测试桌面通知");
        return Show("OA 通知监控 · 测试", "这是一条测试通知。点击可打开窗口。");
    }
}
