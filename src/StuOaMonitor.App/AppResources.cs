using System.Windows;

namespace StuOaMonitor;

/// <summary>
/// 从 App.xaml 合并的资源字典（Resources/Strings.xaml）中读取 UI 文案。
/// 注意：需在 Application.Current 初始化之后调用，通常在 UI 线程使用。
/// </summary>
public static class AppResources
{
    // ── 通用层 ─────────────────────────────────────────────

    /// <summary>尝试读取字符串资源，不存在返回 null。</summary>
    public static string? TryGetString(string key)
        => Application.Current?.TryFindResource(key) as string;

    /// <summary>读取字符串资源，不存在时返回 fallback。</summary>
    public static string GetString(string key, string fallback = "")
        => TryGetString(key) ?? fallback;

    // ── 强类型层：常用 key 暴露为属性 ────────────────────────

    public static string AppDisplayName
        => GetString("AppDisplayName", "汕头大学 OA 通知提醒助手");

    public static string AppTagline
        => GetString("AppTagline");

    public static string AppDisclaimer
        => GetString("AppDisclaimer");
}
