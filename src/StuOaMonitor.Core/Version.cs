using System.Reflection;

namespace StuOaMonitor;

/// <summary>
/// 应用版本信息的只读访问器。
/// 版本号的真值源是 Directory.Build.props 中的 &lt;Version&gt; 属性，
/// 本类仅通过反射从程序集元数据中读取，不存储任何版本字符串。
/// </summary>
public static class Version
{
    /// <summary>
    /// 当前版本号字符串。e.g. 1.0.0
    /// </summary>
    public static readonly string Number = ReadInformationalVersion();

    /// <summary>
    /// 带v的版本号字符串。e.g. v1.0.0
    /// </summary>
    public static readonly string Display = "v" + Number;

    /// <summary>
    /// 获取当前版本号字符串
    /// </summary>
    /// <returns>当前版本号字符串</returns>
    private static string ReadInformationalVersion()
    {
        var asm = typeof(Version).Assembly;
        var info = asm
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(info))
        {
            // 处理 .NET 8+ SDK 可能自动附加的 "+<commit-hash>"
            var plusIndex = info.IndexOf('+');
            return plusIndex >= 0 ? info[..plusIndex] : info;
        }

        // 兜底：从 AssemblyVersion 取 major.minor.patch
        var v = asm.GetName().Version;
        return v is null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
    }
}
