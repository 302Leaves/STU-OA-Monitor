using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace StuOaMonitor;

/// <summary>
/// 程序入口：仅做命令行解析、配置加载、日志初始化、组装 Service 与 GUI。
/// </summary>
public partial class App : Application
{
    private IHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToList();

        // Windows cmd /? 兼容
        if (args.Contains("/?"))
        {
            args.Remove("/?");
            args.Add("--help");
        }

        int days = 3, interval = 600;
        var outDir = "oa_daily";

        // 命令行输入的日志等级
        string? logLevelStr = null;
        var showHelp = false;

        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--help":
                case "-h":
                    showHelp = true;
                    break;
                case "--days":
                    if (i + 1 < args.Count && int.TryParse(args[++i], out var d)) days = d;
                    break;
                case "--interval":
                    if (i + 1 < args.Count && int.TryParse(args[++i], out var iv)) interval = iv;
                    break;
                case "--out":
                    if (i + 1 < args.Count) outDir = args[++i];
                    break;
                case "--loglevel":
                    if (i + 1 < args.Count) logLevelStr = args[++i];
                    break;
            }
        }

        if (showHelp)
        {
            MessageBox.Show(
                "OA 通知监控 - 托盘应用\n\n" +
                "用法：StuOaMonitor.exe [选项]\n\n" +
                "  --days <n>          未设置最早日期时，抓取最近多少天（默认 3）\n" +
                "  --interval <sec>    检查间隔秒数（默认 600）\n" +
                "  --out <dir>         HTML 输出目录（默认 ./oa_daily）\n" +
                "  --loglevel <lvl>    DEBUG / INFO / WARNING / ERROR / CRITICAL\n" +
                "  --help, -h, /?      显示此帮助",
                "帮助");
            Shutdown();
            return;
        }

        if (days < 1) days = 1;
        if (interval < 30) interval = 30;

        var cfg = Config.Load();

        // 日志等级优先级：命令行 > 配置文件 > INFO

        LogLevel useLogLevel;
        String useLogLevelString;
        if (logLevelStr != null)
        {
            useLogLevel = AppLog.ParseString2Level(logLevelStr);
        }
        else
        {
            var cfgLevel = Config.GetString(cfg, "log_level", "INFO").ToUpperInvariant();
            useLogLevel = AppLog.ParseString2Level(cfgLevel);
        }
        useLogLevelString = AppLog.ParseLevel2String(useLogLevel);

        var earliestDateRaw = Config.GetString(cfg, "earliest_date", "");
        string? earliestDate = string.IsNullOrEmpty(earliestDateRaw) ? null : earliestDateRaw;
        var outDirAbs = Path.GetFullPath(outDir);

        // 构建 Host（唯一 ILoggerFactory 来源，级别一次配好）
        _host = Host.CreateDefaultBuilder()
        .ConfigureServices((context, services) =>
        {
            services.AddLogging(builder =>
            {
                builder.ClearProviders();
                builder.SetMinimumLevel(useLogLevel);              // 过滤规则
                builder.AddAppLog(useLogLevel, "oa_monitor.log");  // provider 内部级别
            });

            // 注册你的业务服务
            // OaService 有运行时参数，必须用工厂注册，否则 DI 无法构造
            services.AddSingleton(sp => new OaService(
                days, interval, earliestDate, outDirAbs,
                sp.GetRequiredService<ILoggerFactory>()));

            services.AddTransient<MainWindow>();
        })
        .Build();

        base.OnStartup(e);

        _host.Start();  // 让托管服务 / DI 完整初始化

        // 让 AppLog.GetLogger 走 DI 的 factory
        var diFactory = _host.Services.GetRequiredService<ILoggerFactory>();
        AppLog.SetFactory(diFactory);
        var logger = diFactory.CreateLogger<App>();

        logger.LogInformation(new string('=', 35));
        logger.LogInformation($"程序启动，版本{Version.Display}，日志等级[{useLogLevelString}]");

        // 确保config.json存在
        Config.EnsureExists(logger);

        // 从 DI 容器解析业务服务与 GUI
        // ✅ 改成从 DI 容器解析，让容器把配好的 ILoggerFactory 注入进去
        var service = _host.Services.GetRequiredService<OaService>();
        var gui = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = gui;
        gui.Show();

        // 后台启动：先 seed，再进入轮询
        _ = Task.Run(async () =>
        {
            try
            {
                logger.LogDebug("进入旧信息检查");
                await service.SeedAsync().ConfigureAwait(false);
                logger.LogDebug("进入新信息检查");
                await service.StartBackgroundLoopAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError($"后台启动异常: {ex.Message}");
            }
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _host?.Dispose(); } catch { }
        base.OnExit(e);
    }
}