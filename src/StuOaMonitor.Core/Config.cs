using Microsoft.Extensions.Logging;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace StuOaMonitor;

/// <summary>
/// 配置读写模块
/// 负责加载与保存 config/config.json；管理 earliest_date 配置项。
/// 文件缺失、权限错误、JSON 损坏时自动返回默认配置；支持保留配置未知 key。
/// </summary>
public static class Config
{
    public const string ConfigDir = "config";
    public static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

    /// <summary>
    /// 获取默认配置信息
    /// </summary>
    /// <returns>默认配置字典</returns>
    private static Dictionary<string, JsonNode?> Defaults() => new()
    {
        ["earliest_date"] = "",   // YYYY-MM-DD；空字符串表示按 days 回退
        ["log_level"] = "INFO",   // DEBUG / INFO / WARNING / ERROR / CRITICAL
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
                }
            }
        }
        catch (Exception) { /* 文件缺失/权限/JSON 损坏：回退默认 */ }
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
        File.WriteAllText(ConfigPath, obj.ToJsonString(opts));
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
}