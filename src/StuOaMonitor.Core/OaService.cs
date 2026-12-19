/*
 * OA 业务服务层
 */

using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace StuOaMonitor;

/// <summary>
/// OA 业务服务层，纯业务逻辑
/// 回调：OnNewItems / OnStatusChanged / OnItemsReady
/// </summary>
public class OaService
{
    /// <summary>检查消息参数：指定日期 的最近'几'天</summary>
    public int Days { get; set; }

    /// <summary>检查间隔，单位为分钟</summary>
    public int Interval { get; set; }

    /// <summary>检查消息参数：指定的最早日期</summary>
    public string? EarliestDate { get; set; }

    /// <summary>抓取内容的本地输出目录</summary>
    public string OutDir { get; set; }

    /// <summary>检测到新通知时回调（在后台线程触发，UI 层需自行切回主线程）</summary>
    public Action<List<OaItem>>? OnNewItems { get; set; }

    /// <summary>状态文本变更回调，用于状态栏展示（在后台线程触发）</summary>
    public Action<string>? OnStatusChanged { get; set; }

    /// <summary>单次检查完成后回调，传入本次抓取的全量列表（含无新消息的情况）</summary>
    public Action<List<OaItem>>? OnItemsReady { get; set; }

    /// <summary>已见 URL 集合，用于判断新消息；启动时从本地 meta / html 恢复</summary>
    public HashSet<string> SeenUrls { get; } = new();

    /// <summary>最近一次抓取的全量条目列表，供 UI 刷新表格</summary>
    public List<OaItem> LatestItems { get; private set; } = new();

    /// <summary>保护 SeenUrls 与 LatestItems 并发读写的锁</summary>
    private readonly object _checkLock = new();

    /// <summary>停止信号：Cancel 后后台轮询循环退出</summary>
    private readonly CancellationTokenSource _stopCts = new();

    /// <summary>检查门控：同一时刻只允许一个 CheckOnceAsync 执行，防止并发抓取</summary>
    private readonly SemaphoreSlim _checkGate = new(1, 1);

    /// <summary>pending 合并标志：1 表示"有检查在跑期间又收到请求，当前结束后补跑一次"</summary>
    private int _pendingCheck;

    private readonly ILogger<OaService> _logger;

    public OaService(int days, int interval, string? earliestDate, string outDir)
    {
        Days = days;
        Interval = interval;
        EarliestDate = earliestDate;
        OutDir = outDir;

        _logger = AppLog.GetLogger<OaService>();

        LoadExistingUrls();
    }

    /// <summary>是否已收到停止信号</summary>
    public bool IsStopped => _stopCts.IsCancellationRequested;

    /// <summary>请求停止后台轮询。幂等；不影响当前已进入的检查。</summary>
    public void Stop()
    {
        _logger.LogInformation("收到停止信号，后台轮询即将退出");
        _stopCts.Cancel();
    }

    /// <summary>
    /// 从本地输出目录恢复已抓取 URL 集合：
    /// <list type="bullet">
    ///   <item><c>meta/*.json</c>：该日期的 URL 列表</item>
    ///   <item><c>html/*.html</c>：从页面中的 &lt;a href&gt; 反向提取</item>
    ///   <item><c>index.json</c>：仅做读取（不使用）</item>
    /// </list>
    /// 文件损坏或缺失时静默跳过，不阻断启动。
    /// </summary>
    private void LoadExistingUrls()
    {
        OnStatusChanged?.Invoke("正在加载本地已抓取记录");
        if (!Directory.Exists(OutDir))
        {
            _logger.LogInformation("输出目录不存在，跳过本地记录恢复：{Dir}", OutDir);
            return;
        }

        var metaDir = Path.Combine(OutDir, "meta");
        if (Directory.Exists(metaDir))
        {
            foreach (var fname in Directory.GetFiles(metaDir).OrderBy(x => x, StringComparer.Ordinal))
            {
                if (!fname.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(fname));
                    if (list != null)
                        foreach (var u in list)
                            SeenUrls.Add(u);
                    else
                        _logger.LogWarning("meta 文件内容为 null，已跳过：{File}", fname);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning("读取 meta 文件失败，已跳过：{File}，{Msg}", fname, ex.Message);
                }
            }
        }

        // index.json 保留读取（不使用）
        var indexPath = Path.Combine(OutDir, "index.json");
        if (File.Exists(indexPath))
        {
            try { _ = File.ReadAllText(indexPath); }
            catch (Exception ex) { _logger.LogDebug("读取 index.json 失败（不影响功能）：{Msg}", ex.Message); }
        }

        var htmlDir = Path.Combine(OutDir, "html");
        if (Directory.Exists(htmlDir))
        {
            foreach (var fname in Directory.GetFiles(htmlDir))
            {
                if (!fname.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var content = File.ReadAllText(fname);
                    foreach (var u in Renderer.ExtractUrls(content))
                        SeenUrls.Add(u);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning("解析 html 文件失败，已跳过：{File}，{Msg}", fname, ex.Message);
                }
            }
        }
        _logger.LogInformation("本地已抓取记录恢复完成，共 {Count} 条已见 URL", SeenUrls.Count);
    }

    /// <summary>初始化种子抓取：程序启动首次抓取，补全历史、标记已读，写入本地文件。</summary>
    public async Task SeedAsync()
    {
        _logger.LogInformation("开始初始化种子抓取……");
        OnStatusChanged?.Invoke("正在初始化抓取……");
        await RunCheckCoreAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 初始化种子抓取：程序启动首次抓取，补全历史、标记已读，写入本地文件。
    /// 不走 <see cref="_checkGate"/>，由调用方保证只在启动时调用一次。
    /// </summary>
    /// <returns>Task，表示异步抓取完成</returns>
    public async Task CheckOnceAsync()
    {
        OnStatusChanged?.Invoke("正在检查……");
        await RunCheckCoreAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 请求一次检查（手动 / 轮询共用入口）。
    /// 若已有检查在进行，标记 pending 后立即返回；
    /// 当前检查结束后若发现 pending，会立即再执行一次。
    /// 这样无论来自手动触发还是后台轮询，都共享同一门控，不会并发。
    /// 多次请求合并为最多一次额外检查，不做无界排队。
    /// </summary>
    /// <returns>Task，表示本次请求（含可能的补跑）完成</returns>
    public async Task RequestCheckAsync()
    {
        if (await _checkGate.WaitAsync(0).ConfigureAwait(false))
        {
            try
            {
                // ① 先清掉可能残留的 pending（上一次的"
                //   用户点完了但在检查结束后没被消费"）
                Interlocked.Exchange(ref _pendingCheck, 0);

                // ② 执行首次检查
                await CheckOnceAsync().ConfigureAwait(false);

                // ③ 如果期间用户点过，补跑一次；补跑期间再点也不续跑
                if (Interlocked.Exchange(ref _pendingCheck, 0) == 1)
                {
                    await CheckOnceAsync().ConfigureAwait(false);
                    // ④ 第二次结束后清掉 pending，防止残留影响"下一次"
                    Interlocked.Exchange(ref _pendingCheck, 0);
                }
            }
            finally { _checkGate.Release(); }
        }
        else
        {
            // 门锁着：记为"待补一次"。多次点击自动合并为 1
            // 有检查在跑，记一笔"待补一次"；多次请求合并为一次
            Interlocked.Exchange(ref _pendingCheck, 1);
            _logger.LogDebug("请求立即检查时，已有检查在进行，本次请求合并为补跑一次");
        }
    }

    /// <summary>
    /// 检查业务核心：抓取 → 求新条目 → 更新已见集 → 触发回调 → 按新日期写本地文件。
    /// 网络异常时保留旧 <see cref="LatestItems"/> 并触发 <see cref="OnItemsReady"/>，
    /// 让 UI 回到稳态而非卡在"检查中…"。
    /// </summary>
    private async Task RunCheckCoreAsync()
    {
        List<OaItem> items;
        try
        {
            items = await OaFetcher.FetchNewsListAsync(Days, EarliestDate).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // 网络问题：保留旧 latest_items，并触发 GUI 恢复稳态
            _logger.LogError(e, "单次检查抓取异常（Days={Days}, EarliestDate={EarliestDate}）", Days, EarliestDate);
            OnItemsReady?.Invoke(LatestItems);
            return;
        }

        List<OaItem> newItems;
        lock (_checkLock)
        {
            newItems = items
                .Where(it => !string.IsNullOrEmpty(it.Url) && !SeenUrls.Contains(it.Url!))
                .ToList();
            foreach (var it in newItems)
                SeenUrls.Add(it.Url!);
            LatestItems = items;
        }

        OnItemsReady?.Invoke(LatestItems);   // 无新消息也刷新 GUI

        if (newItems.Count > 0)
        {
            _logger.LogInformation("发现 {Count} 条新消息", newItems.Count);
            OnNewItems?.Invoke(newItems);
        }

        var newDates = newItems
            .Where(x => !string.IsNullOrEmpty(x.Date))
            .Select(x => x.Date!)
            .ToHashSet();
        WriteDailyFiles(items, newDates);
    }

    /// <summary>
    /// 启动后台轮询任务：循环调用 <see cref="RequestCheckAsync"/> 并按 <see cref="Interval"/> 等待。
    /// 监听 <see cref="_stopCts"/>，收到取消信号后退出。
    /// </summary>
    /// <returns>Task，后台轮询任务本身（调用方一般 fire-and-forget）</returns>
    public Task StartBackgroundLoopAsync()
    {
        return Task.Run(async () =>
        {
            while (!_stopCts.IsCancellationRequested)
            {
                try { await RequestCheckAsync().ConfigureAwait(false); }
                catch (Exception e)
                {
                    _logger.LogError(e, "单次检查抓取异常（Days={Days}, EarliestDate={EarliestDate}）", Days, EarliestDate);
                }

                for (var i = 0; i < (Interval * 60); i++)
                {
                    if (_stopCts.IsCancellationRequested) return;
                    try { await Task.Delay(1000, _stopCts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return; }
                }
            }
        });
    }

    /// <summary>
    /// 按日期分组渲染并写入 html / meta / index（全量快照）。
    /// 只渲染 <paramref name="onlyDates"/> 中列出的日期；空集合时不做任何写入。
    /// </summary>
    /// <param name="items">本次抓取拿到的全部条目</param>
    /// <param name="onlyDates">仅渲染这些日期（通常是本次新增条目所属日期）</param>
    private void WriteDailyFiles(List<OaItem> items, HashSet<string> onlyDates)
    {
        if (onlyDates.Count == 0) return;
        var groups = Renderer.GroupByDate(items);
        foreach (var kv in groups)
        {
            if (!onlyDates.Contains(kv.Key)) continue;
            try
            {
                Renderer.RenderDay(kv.Key, kv.Value, OutDir);
                _logger.LogDebug("已写入 {Date} 的本地文件，共 {Count} 条", kv.Key, kv.Value.Count);
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "写入 {Date} html 与 json 文件失败", kv.Key);
            }
        }
    }

}
