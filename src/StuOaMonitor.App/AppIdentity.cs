using System.Reflection;
using System.Runtime.InteropServices;

namespace StuOaMonitor;

/// <summary>
/// 用于获取 GUID 相关的信息
/// </summary>
internal static class AppIdentity
{
    private static readonly string Guid = GetGuid();

    public static string MutexName => $"StuOaMonitor_{Guid}";
    public static string PipeName => $"StuOaMonitor_Activate_{Guid}";

    /// <summary>
    /// 获取 GUID
    /// </summary>
    /// <returns></returns>
    /// <exception cref="InvalidOperationException"></exception>
    private static string GetGuid()
    {
        var attr = Assembly.GetExecutingAssembly().GetCustomAttribute<GuidAttribute>();
        return attr?.Value.Replace("-", "") ?? throw new InvalidOperationException("程序集未定义 GuidAttribute");
    }
}
