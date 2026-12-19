using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace StuOaMonitor;

/// <summary>
/// 配置读写模块
/// 负责加载与保存 config/config.json；管理 earliest_date / days / check_interval_minutes 配置项。
/// 文件缺失、权限错误、JSON 损坏时自动返回默认配置；支持保留配置未知 key。
/// 不接受 null 值
/// </summary>
public static class Config
{
    public const string ConfigDir = "config";
    public static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

    private static readonly ILogger _logger = AppLog.GetLogger("StuOaMonitor.Config");

    /// <summary>
    /// 获取默认配置信息
    /// </summary>
    /// <returns>默认配置字典</returns>
    private static Dictionary<string, JsonNode?> Defaults() => new()
    {
        ["earliest_date"] = "",   // YYYY-MM-DD；空字符串表示按 days 回退
        ["days"] = 3,             // 未设置最早日期时，回退抓取最近多少天（>=1）
        ["check_interval_minutes"] = 5, // 检查间隔（单位为分钟，1~60）
        ["log_level"] = "INFO",   // DEBUG / INFO / WARNING / ERROR / CRITICAL

        // 窗口设置
        ["window_topmost"] = false,         // 窗口置顶
        ["window_remember_bounds"] = false, // 记录上次窗口位置与大小
        ["window_fixed_size"] = false,      // 固定窗口大小
        ["window_maximized"] = false,       // 程序退出时窗口是否最大化
        ["window_left"] = 0,                // 窗口左上角的x坐标
        ["window_top"] = 0,                 // 窗口左上角的y坐标
        ["window_width"] = 0,               // 窗口宽
        ["window_height"] = 0,              // 窗口高
    };

    /// <summary>
    /// 检查，若 config/config.json 不存在，则以默认值创建一份。
    /// 不覆盖已有文件，不修改现有内容。
    /// </summary>
    /// <param name="logger">可选，用于记录生成结果；传 null 则静默</param>
    public static void EnsureExists(ILogger? logger = null)
    {
        if (File.Exists(ConfigPath)) return;

        try
        {
            Save(null);   // Save(null) 会写入完整默认配置
            logger?.LogInformation($"已生成默认配置文件：{ConfigPath}");
        }
        catch (Exception ex)
        {
            // 生成失败不应阻止程序启动；下次保存设置时会再尝试写
            logger?.LogWarning($"生成默认配置文件失败：{ex.Message}");
        }
    }

    /// <summary>加载配置，合并默认值，保留未知 key。</summary>
    public static Dictionary<string, JsonNode?> Load()
    {
        var cfg = Defaults();
        try
        {
            if (File.Exists(ConfigPath))
            {
                var text = File.ReadAllText(ConfigPath);
                if (JsonNode.Parse(text) is JsonObject root)
                {
                    foreach (var kv in root)
                        cfg[kv.Key] = kv.Value?.DeepClone();
                    _logger.LogDebug("已加载配置文件：{Path}（{Count} 项）", ConfigPath, root.Count);
                }
                else _logger.LogWarning("配置文件根节点不是 JSON 对象，已回退默认配置");
            }
            else _logger.LogDebug("配置文件不存在，使用默认配置");
        }
        catch (JsonException ex)
        {
            _logger.LogWarning("配置文件 JSON 解析失败，已回退默认配置：{Msg}", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("读取配置文件失败，已回退默认配置：{Msg}", ex.Message);
        }

        return cfg;
    }

    /// <summary>保存配置到 config/config.json（自动创建 config 目录）。</summary>
    public static void Save(Dictionary<string, JsonNode?>? cfg)
    {
        var data = Defaults();
        if (cfg != null)
            foreach (var kv in cfg)
                data[kv.Key] = kv.Value;

        Directory.CreateDirectory(ConfigDir);
        var obj = new JsonObject();
        foreach (var kv in data)
            obj[kv.Key] = kv.Value;

        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        try
        {
            File.WriteAllText(ConfigPath, obj.ToJsonString(opts));
            _logger.LogDebug("保存配置完毕：{Path}", ConfigPath);
        }
        catch (Exception ex)
        {
            _logger.LogError("保存配置失败：{Path}，{Msg}", ConfigPath, ex.Message);
            throw;
        }
    }

    /// <summary>
    /// 获取指定参数
    /// </summary>
    /// <param name="cfg"></param>
    /// <param name="key"></param>
    /// <param name="defaultValue"></param>
    /// <returns></returns>
    public static string GetString(Dictionary<string, JsonNode?> cfg, string key, string defaultValue = "")
    {
        if (cfg.TryGetValue(key, out var node) && node != null)
        {
            try { return node.GetValue<string>() ?? defaultValue; }
            catch { return defaultValue; }
        }
        return defaultValue;
    }

    /// <summary>
    /// 设置指定参数
    /// </summary>
    /// <param name="cfg"></param>
    /// <param name="key"></param>
    /// <param name="value"></param>
    public static void SetString(Dictionary<string, JsonNode?> cfg, string key, string value)
        => cfg[key] = JsonValue.Create(value);

    /// <summary>
    /// 获取指定整数参数；缺失、类型不符或无法解析时返回 <paramref name="defaultValue"/>。
    /// 同时兼容 JSON 数字与数字字符串（手改配置文件的常见情况）。
    /// </summary>
    /// <param name="cfg"></param>
    /// <param name="key"></param>
    /// <param name="defaultValue"></param>
    /// <returns></returns>
    public static int GetInt(Dictionary<string, JsonNode?> cfg, string key, int defaultValue = 0)
    {
        if (!cfg.TryGetValue(key, out var node) || node is null) return defaultValue;

        try { return node.GetValue<int>(); }
        catch { /* 可能是字符串形式，继续尝试 */ }

        try { return int.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture); }
        catch
        {
            _logger.LogWarning("配置项 {Key} 无法解析为整数，已回退默认值 {Default}", key, defaultValue);
            return defaultValue;
        }
    }

    /// <summary>
    /// 设置指定整数参数（以 JSON 数字写入）
    /// </summary>
    /// <param name="cfg"></param>
    /// <param name="key"></param>
    /// <param name="value"></param>
    public static void SetInt(Dictionary<string, JsonNode?> cfg, string key, int value)
        => cfg[key] = JsonValue.Create(value);

    /// <summary>
    /// 获取指定双精度浮点参数；缺失、类型不符或无法解析时返回 <paramref name="defaultValue"/>。
    /// 同时兼容 JSON 数字与数字字符串（手改配置文件的常见情况）。
    /// 用于读取窗口 Left / Top / Width / Height 等坐标与尺寸值。
    /// 注意：JSON 标准本身不含 NaN/Infinity；这里额外拦截手改文件时可能写入的
    /// "NaN" / "Infinity" 字符串，避免非法值污染窗口布局（非有限值一律回退默认值）。
    /// </summary>
    /// <param name="cfg"></param>
    /// <param name="key"></param>
    /// <param name="defaultValue"></param>
    /// <returns></returns>
    public static double GetDouble(Dictionary<string, JsonNode?> cfg, string key, double defaultValue = 0)
    {
        if (!cfg.TryGetValue(key, out var node) || node is null) return defaultValue;

        // 1. 优先按 JSON 数字读取；元素若为整数（如 0、100）也能成功转 double
        double value;
        try { value = node.GetValue<double>(); }
        catch
        {
            // 2. 兼容数字字符串（手改配置常见，如 "800.5"）；用固定区域性解析小数点
            if (node.GetValueKind() == JsonValueKind.String &&
                double.TryParse(node.GetValue<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                value = parsed;
            else
                return defaultValue;
        }

        // 3. 拦截非有限值（NaN / ±Infinity）：坐标与尺寸不应为这些值，回退默认
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            _logger.LogWarning("配置项 {Key} 为非有限值，已回退默认值 {Default}", key, defaultValue);
            return defaultValue;
        }

        return value;
    }

    /// <summary>
    /// 设置指定双精度浮点参数（以 JSON 数字写入）。
    /// 防御性处理：System.Text.Json 不允许把 NaN / Infinity 序列化为合法 JSON，
    /// 直接 Create 会在 Save 时抛异常。故非有限值统一兜底为 0，保证配置文件始终可写、可读。
    /// </summary>
    /// <param name="cfg"></param>
    /// <param name="key"></param>
    /// <param name="value"></param>
    public static void SetDouble(Dictionary<string, JsonNode?> cfg, string key, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            _logger.LogWarning("配置项 {Key} 传入非有限值，已兜底为 0", key);
            value = 0;
        }
        cfg[key] = JsonValue.Create(value);
    }

    /// <summary>
    /// 获取指定布尔参数；缺失、类型不符或无法解析时返回 <paramref name="defaultValue"/>。
    /// 兼容 JSON 布尔值以及手改配置时常见的 "true"/"false" 字符串、0/1 数字。
    /// </summary>
    public static bool GetBool(Dictionary<string, JsonNode?> cfg, string key, bool defaultValue = false)
    {
        if (!cfg.TryGetValue(key, out var node) || node is null) return defaultValue;

        try { return node.GetValue<bool>(); }
        catch { /* 可能是字符串或数字形式，继续尝试 */ }

        try { return bool.Parse(node.GetValue<string>()); }
        catch { }

        try { return node.GetValue<int>() != 0; }
        catch { }

        try { return int.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture) != 0; }
        catch
        {
            _logger.LogWarning("配置项 {Key} 无法解析为布尔值，已回退默认值 {Default}", key, defaultValue);
            return defaultValue;
        }
    }

    /// <summary>
    /// 设置指定布尔参数（以 JSON 布尔值 true/false 写入）
    /// </summary>
    public static void SetBool(Dictionary<string, JsonNode?> cfg, string key, bool value)
        => cfg[key] = JsonValue.Create(value);
}
