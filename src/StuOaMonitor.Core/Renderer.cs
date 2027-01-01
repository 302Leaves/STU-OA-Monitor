using Microsoft.Extensions.Logging;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StuOaMonitor;

/// <summary>
/// 渲染输出模块：按日期分组 → html/*.html / meta/*.json / index.json。
/// 列表页为倒序，输出反转后由早到晚。
/// </summary>
public static class Renderer
{
    private static readonly ILogger _logger = AppLog.GetLogger("StuOaMonitor.Renderer");

    /// <summary>
    /// html 模板
    /// </summary>
    private const string HtmlTemplate = """
<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>$date 通知汇总</title>
<style>
  :root { color-scheme: light; }
  body { font-family: "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", sans-serif;
         margin: 24px; color: #222; }
  h1 { font-size: 20px; margin: 0 0 8px; }
  .meta { color: #666; font-size: 13px; margin-bottom: 16px; }
  table { border-collapse: collapse; width: 100%; }
  th, td { border: 1px solid #ddd; padding: 8px 12px; text-align: left; vertical-align: top; }
  th { background: #f5f5f5; font-weight: 600; }
  tbody tr:nth-child(even) { background: #fafafa; }
  a { color: #0366d6; text-decoration: none; }
  a:hover { text-decoration: underline; }
</style>
</head>
<body>
<h1>$date 通知汇总</h1>
<div class="meta">共 $count 条 · 按发布时间由早到晚排列</div>
<table>
<thead>
<tr><th style="width:72%">标题</th><th style="width:28%">发布单位</th></tr>
</thead>
<tbody>
$rows
</tbody>
</table>
</body>
</html>
""";

    /// <summary>
    /// 从 HTML 中提取 &lt;a href="..."&gt; 链接的正则；
    /// 用于旧 html 备份反向构建已见 URL 集合（见 <see cref="ExtractUrls"/>）。
    /// </summary>
    private static readonly Regex HrefRe = new(
        "<a\\b[^>]*href=[\"']([^\"']+)[\"']",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// meta/*.json 序列化选项：不转义中文（&amp;、&lt;、非 ASCII 字符原样输出），便于人工查看。
    /// 不缩进，单行紧凑。
    /// </summary>
    private static readonly JsonSerializerOptions MetaJsonOpt = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// index.json 序列化选项：缩进格式 + 不转义中文，便于版本控制 diff 阅读。
    /// </summary>
    private static readonly JsonSerializerOptions IndexJsonOpt = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// 按 <see cref="OaItem.Date"/> 分组，保持原列表内顺序（即 OA 列表页的倒序）。
    /// 日期为空的条目会被跳过，不进入任何分组。
    /// </summary>
    /// <param name="items">待分组的通知条目（通常为本次抓取的全量列表）</param>
    /// <returns>日期字符串（<c>yyyy-MM-dd</c>）→ 该日条目列表的字典</returns>
    public static Dictionary<string, List<OaItem>> GroupByDate(List<OaItem> items)
    {
        var groups = new Dictionary<string, List<OaItem>>();
        foreach (var it in items)
        {
            if (string.IsNullOrEmpty(it.Date)) continue;
            if (!groups.TryGetValue(it.Date!, out var list))
            {
                list = new List<OaItem>();
                groups[it.Date!] = list;
            }
            list.Add(it);
        }
        return groups;
    }

    /// <summary>
    /// 从 HTML 文本中提取所有 <c>&lt;a href="..."&gt;</c> 的链接并 HTML 反转义。
    /// 用于启动时从旧 html 文件反向恢复已见 URL 集合，作为 meta/*.json 缺失时的兜底。
    /// </summary>
    /// <param name="htmlText">html 文件的完整内容</param>
    /// <returns>反转义后的 URL 集合（自动去重）</returns>
    public static HashSet<string> ExtractUrls(string htmlText)
    {
        var set = new HashSet<string>();
        foreach (Match m in HrefRe.Matches(htmlText))
            set.Add(WebUtility.HtmlDecode(m.Groups[1].Value));
        return set;
    }

    /// <summary>
    /// 把某一天的通知渲染为：
    /// <list type="bullet">
    ///   <item><c>{outputDir}/html/{dateStr}.html</c>：静态页面</item>
    ///   <item><c>{outputDir}/meta/{dateStr}.json</c>：该日全部 URL（正序）</item>
    ///   <item><c>{outputDir}/index.json</c>：日期 → 条数索引（会增量合并已有条目）</item>
    /// </list>
    /// 条目顺序按 <see cref="OaItem"/> 列表倒序反转为「早 → 晚」。
    /// </summary>
    /// <param name="dateStr">日期字符串，格式 <c>yyyy-MM-dd</c></param>
    /// <param name="items">该日的全部通知条目（列表页原顺序为倒序）</param>
    /// <param name="outputDir">输出根目录；会自动创建 <c>html/</c> 与 <c>meta/</c> 子目录</param>
    /// <returns>生成的 html 文件绝对路径</returns>
    public static string RenderDay(string dateStr, List<OaItem> items, string outputDir)
    {
        var htmlDir = Path.Combine(outputDir, "html");
        var metaDir = Path.Combine(outputDir, "meta");
        Directory.CreateDirectory(htmlDir);
        Directory.CreateDirectory(metaDir);

        var ordered = Enumerable.Reverse(items).ToList();   // 倒序 → 正序（早 → 晚）

        var rowsSb = new StringBuilder();
        foreach (var it in ordered)
        {
            var title = WebUtility.HtmlEncode(it.Title ?? "");
            var url = WebUtility.HtmlEncode(it.Url ?? "");
            var dept = WebUtility.HtmlEncode(it.Department ?? "");
            rowsSb.Append(
                $"<tr><td><a href=\"{url}\" target=\"_blank\" rel=\"noopener\">{title}</a></td>" +
                $"<td>{dept}</td></tr>\n");
        }

        var page = HtmlTemplate
            .Replace("$date", dateStr)
            .Replace("$count", ordered.Count.ToString())
            .Replace("$rows", rowsSb.ToString());

        var htmlPath = Path.Combine(htmlDir, $"{dateStr}.html");
        File.WriteAllText(htmlPath, page, Encoding.UTF8);

        var metaPath = Path.Combine(metaDir, $"{dateStr}.json");
        var metaUrls = ordered.Select(x => x.Url ?? "").ToList();
        File.WriteAllText(metaPath, JsonSerializer.Serialize(metaUrls, MetaJsonOpt), Encoding.UTF8);

        // 更新 index.json
        var indexPath = Path.Combine(outputDir, "index.json");
        Dictionary<string, int> index;
        try
        {
            if (File.Exists(indexPath))
                index = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(indexPath))
                        ?? new Dictionary<string, int>();
            else
                index = new Dictionary<string, int>();
        }
        catch { index = new Dictionary<string, int>(); }

        index[dateStr] = ordered.Count;
        File.WriteAllText(indexPath, JsonSerializer.Serialize(index, IndexJsonOpt), Encoding.UTF8);

        _logger.LogInformation("已保存：{htmlPath} 和 {metaPath}，共 {Count} 条",
            htmlPath, metaPath, ordered.Count);
        return htmlPath;
    }
}
