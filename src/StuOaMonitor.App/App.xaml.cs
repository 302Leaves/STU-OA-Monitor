using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Windows;

namespace StuOaMonitor;

/// <summary>
/// 程序入口：仅做命令行解析、配置加载、日志初始化、组装 Service 与 GUI。
/// </summary>
public partial class App : Application
{
    private IHost? _host;

    /// <summary>主窗口</summary>
    private MainWindow? _mainWindow;

    // ===== 单实例相关 =====

    // 静态持有，防止被 GC 提前回收导致单实例保护在运行中途失效
    private static Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        // ===== 单实例检测：必须放在最前面 =====
        bool isNewInstance;
        try
        {
            _singleInstanceMutex = new Mutex(true, AppIdentity.MutexName, out isNewInstance);
        }
        catch (UnauthorizedAccessException)
        {
            // 权限不足（例如已有管理员实例占用了全局互斥量），保守视为已有实例
            isNewInstance = false;
        }

        if (!isNewInstance)
        {
            // 当前线程并未拥有该 Mutex，不能 ReleaseMutex，直接 Dispose 即可
            _singleInstanceMutex?.Dispose();
            _singleInstanceMutex = null;

            SignalExistingInstance(AppIdentity.PipeName); // 通知旧实例
            Shutdown();
            return;
        }

        int days = 3, interval = 5;
        var outDir = "oa_daily";

        var cfg = Config.Load();

        // 抓取天数优先级：配置文件 days > 默认 3
        days = Config.GetInt(cfg, "days", days);
        // 检查间隔
        interval = Config.GetInt(cfg, "check_interval_minutes", interval);

        if (days < 1) days = 1;
        if (interval < 1) interval = 1;

        // 日志等级优先级：配置文件 > INFO
        LogLevel useLogLevel;
        String useLogLevelString;
        var cfgLevel = Config.GetString(cfg, "log_level", "INFO").ToUpperInvariant();
        useLogLevel = AppLog.ParseString2Level(cfgLevel);
        useLogLevelString = AppLog.ParseLevel2String(useLogLevel);

        var earliestDateRaw = Config.GetString(cfg, "earliest_date", "");
        string? earliestDate = string.IsNullOrEmpty(earliestDateRaw) ? null : earliestDateRaw;
        var outDirAbs = Path.GetFullPath(outDir);

        try
        {
            // 构建 Host（唯一 ILoggerFactory 来源，级别一次配好）
            _host = Host.CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                services.AddLogging(builder =>
                {
                    builder.ClearProviders();

                    // 把 MEL 层过滤设到最宽松（Trace），让所有级别的日志都流入 AppLogProvider，
                    // 真正的级别过滤由 AppLog.MinLevel 在 Provider 内动态控制。
                    // 这样运行时切换日志等级时，不需要重建 ILoggerFactory。
                    // 实现日志等级修改的动态生效
                    builder.SetMinimumLevel(LogLevel.Trace);           // 过滤规则

                    builder.AddAppLog(useLogLevel, "oa_monitor.log");  // provider 内部级别
                });

                // 注册你的业务服务
                // OaService 有运行时参数，必须用工厂注册，否则 DI 无法构造
                services.AddSingleton(sp => new OaService(
                    days, interval, earliestDate, outDirAbs));

                services.AddTransient<MainWindow>();
            })
            .Build();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[App] Host 构建失败：{ex}");
            throw;
        }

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
        _mainWindow = gui;
        gui.Show();

        // 后台启动：先 seed，再进入轮询
        _ = Task.Run(async () =>
        {
            try
            {
                logger.LogDebug("开始旧信息检查");
                await service.SeedAsync().ConfigureAwait(false);
                logger.LogInformation("初始化抓取完成，开始后台轮询");
                await service.StartBackgroundLoopAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "后台启动异常");
            }
        });

        _ = Task.Run(() => ActivationServer.RunAsync(() =>
        {
            _mainWindow?.ShowMainWindow();
        }));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _host?.Dispose(); }
        catch (Exception ex) { Trace.WriteLine($"[App] Host 释放异常：{ex.GetType().Name}: {ex.Message}"); }
        base.OnExit(e);
    }

    /// <summary>
    /// 通过命名管道向已在运行的旧实例发送激活指令，请求其将主窗口从托盘恢复并置前。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 本方法供**重复启动的新实例**调用：单实例检测（<see cref="Mutex"/>）失败后，
    /// 新实例不会自行接管窗口显示，而是退居为“信使”角色——向旧实例的
    /// <see cref="ActivationServer"/> 发送一条 <c>ACTIVATE</c> 文本消息，随后立即退出。
    /// 窗口的实际恢复逻辑由旧实例在 UI 线程上完成，从而绕开
    /// “窗口隐藏到托盘后 <see cref="System.Diagnostics.Process.MainWindowHandle"/> 为 0”
    /// 所导致的 Win32 激活路径失效问题。
    /// </para>
    /// <para>
    /// 本方法为**尽力而为（best-effort）**语义：管道连接失败、旧实例正在退出、
    /// 旧实例尚未完成管道服务端初始化等情况，均会被静默吞掉而不抛出异常，
    /// 以保证新实例能够干净地结束，不会因激活失败而阻塞退出流程。
    /// </para>
    /// <para>
    /// <b>安全性：</b>管道服务端以 <see cref="System.IO.Pipes.PipeOptions.CurrentUserOnly"/>
    /// 创建，因此只有**同一登录用户**下的进程能够连接并触发激活，跨用户无法利用此通道。
    /// </para>
    /// </remarks>
    /// <param name="pipeName">
    /// 目标命名管道的名称。调用方应传入 <see cref="AppIdentity.PipeName"/>，
    /// 该值与 Mutex 共享同一程序集 GUID，确保与旧实例监听的管道一致。
    /// 传入非法或不存在的名称不会抛出异常，而是连接超时后静默返回。
    /// </param>
    private static void SignalExistingInstance(string pipeName)
    {
        bool hasError = true;
        try
        {
            using var client = new NamedPipeClientStream(
                ".",
                pipeName,
                PipeDirection.Out);

            // 短暂等待，避免旧实例尚未启动管道服务端
            client.Connect(1500);

            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine("ACTIVATE");
            hasError = false;
        }
        catch (TimeoutException ex)
        {
            // 最常见：旧实例还在启动中（管道服务端未就绪），
            // 或旧实例已异常退出但互斥量尚未释放。
            Trace.WriteLine($"[App] 激活旧实例超时：{ex.GetType().Name}: {ex.Message}");

        }
        catch (UnauthorizedAccessException ex)
        {
            // 权限问题：典型场景是旧实例以管理员身份运行，
            // 新实例以普通权限启动，无法连接对方创建的管道。
            Trace.WriteLine($"[App] 激活旧实例权限不足：{ex.GetType().Name}: {ex.Message}");
        }
        catch (Exception ex)
        {
            // 其他通信错误（IOException 等）
            Trace.WriteLine($"[App] 激活旧实例失败：{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            // 如果激活失败，才需要出现这个弹窗提示
            if (hasError)
            {
                // 无 owner 窗口（MainWindow 此时为 null），直接无父窗口弹出；
                // 显式指定 button/image，避免使用带 MessageBoxResult 的重载导致签名歧义。
                MessageBox.Show(
                    "程序已在运行",
                    "StuOaMonitor",
                    MessageBoxButton.OK);
            }
        }
    }
}
