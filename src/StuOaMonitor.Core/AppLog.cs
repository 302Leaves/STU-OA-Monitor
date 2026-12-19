using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text;

namespace StuOaMonitor;

public static class AppLog
{
    /// <summary>
    /// 日志文件路径
    /// </summary>
    public static string? LogFilePath;

    private static volatile LogLevel _minLevel = LogLevel.Information;

    /// <summary>
    /// 全局最低日志级别。
    /// 修改后对新产生的日志立即生效：所有 <see cref="AppLogMELLogger"/> 在每次
    /// <see cref="ILogger.IsEnabled"/> 检查时都会重新读取此值，无需重建 logger。
    /// </summary>
    public static LogLevel MinLevel
    {
        get => _minLevel;
        set => _minLevel = value;
    }

    private static ILoggerFactory _factory = NullLoggerFactory.Instance;

    /// <summary>
    /// 获取 logger 对象，用于无法实例化的 static 类
    /// </summary>
    /// <param name="category">logger名</param>
    /// <returns></returns>
    public static ILogger GetLogger(string category) => new LateBoundLogger(category);

    /// <summary>
    /// 获取 logger 对象，用于可实例化的类
    /// </summary>
    /// <typeparam name="T">类名，将被用作 logger 名</typeparam>
    /// <returns></returns>
    public static ILogger<T> GetLogger<T>() => new LateBoundLogger<T>();

    /// <summary>
    /// 设置日志工厂
    /// </summary>
    /// <param name="factory"></param>
    public static void SetFactory(ILoggerFactory factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    /// <summary>
    /// 将日志等级字符串转换为 LogLevel 日志等级
    /// </summary>
    /// <param name="s"></param>
    /// <param name="fallback"></param>
    /// <returns></returns>
    public static LogLevel ParseString2Level(string? s, LogLevel fallback = LogLevel.Information)
    {
        if (string.IsNullOrWhiteSpace(s)) return fallback;

        var text = s.Trim().ToUpperInvariant();
        // 常见简写映射到 LogLevel 枚举名（Enum.TryParse 只认枚举名）
        text = text switch
        {
            "WARN" => "WARNING",
            "INFO" => "INFORMATION",
            "FATAL" => "CRITICAL",
            _ => text,
        };

        // 屏蔽纯数字写法（Enum.TryParse 会把 "3" 解析成 Warning，容易误配）
        if (char.IsDigit(text[0])) return fallback;

        if (!Enum.TryParse<LogLevel>(text, ignoreCase: true, out var level)) return fallback;

        // None 会让所有日志静默消失，不视为合法配置
        if (level == LogLevel.None) return fallback;

        return level;
    }

    /// <summary>
    /// 将 LogLevel 日志等级转换为字符串
    /// </summary>
    /// <param name="level"></param>
    /// <returns></returns>
    public static string ParseLevel2String(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO",
        LogLevel.Warning => "WARNING",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "CRITICAL",
        LogLevel.None => "NONE",
        _ => "INFO",   // 非法枚举值兜底
    };

    /// <summary>
    /// 按 category 名延迟绑定。每次调用才解析当前 factory 的 logger。
    /// </summary>
    private sealed class LateBoundLogger : ILogger
    {
        private readonly string _category;
        public LateBoundLogger(string category) => _category = category;

        private ILogger Inner => _factory.CreateLogger(_category);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            => Inner.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => Inner.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
            => Inner.Log(logLevel, eventId, state, exception, formatter);
    }

    /// <summary>
    /// 泛型版本，转发到 <see cref="ILoggerFactory.CreateLogger{T}"/>（category 自动为 T 全名）。
    /// </summary>
    private sealed class LateBoundLogger<T> : ILogger<T>
    {
        private ILogger<T> Inner => _factory.CreateLogger<T>();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            => Inner.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => Inner.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
            => Inner.Log(logLevel, eventId, state, exception, formatter);
    }
}

/// <summary>
/// MEL Provider，复刻原AppLog行为：控制台 + 简单文件追加，无轮转
/// </summary>
public class AppLogProvider : ILoggerProvider
{
    // private readonly LogLevel _minLevel;
    private readonly StreamWriter? _fileWriter;
    private readonly object _lock = new();

    /// <param name="minLevel">最低输出级别</param>
    /// <param name="logFilename">日志文件路径；null则不输出文件</param>
    public AppLogProvider(LogLevel minLevel, string? logFilename)
    {
        // 关键：由 Provider 构造时把配置值写入全局静态字段。
        // 运行期由 PageLogSetting 直接改 AppLog.MinLevel，无需重建 Provider。
        AppLog.MinLevel = minLevel;

        if (!string.IsNullOrEmpty(logFilename))
        {
            try
            {
                var dir = Path.GetDirectoryName(logFilename);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                // AppLog静态类中持有
                AppLog.LogFilePath = logFilename;

                _fileWriter = new StreamWriter(logFilename, append: true, encoding: Encoding.UTF8)
                {
                    AutoFlush = true
                };
            }
            catch
            {
                _fileWriter = null;
            }
        }
    }

    public ILogger CreateLogger(string categoryName)
    {
        return new AppLogMELLogger(categoryName, _fileWriter, _lock);
    }

    public void Dispose()
    {
        _fileWriter?.Flush();
        _fileWriter?.Dispose();
    }
}

internal class AppLogMELLogger : ILogger
{
    private readonly string _categoryName;
    private readonly StreamWriter? _fileWriter;
    private readonly object _lock;
    private const string DateFmt = "yyyy-MM-dd HH:mm:ss";

    public AppLogMELLogger(string categoryName, StreamWriter? fileWriter, object @lock)
    {
        _categoryName = categoryName;
        _fileWriter = fileWriter;
        _lock = @lock;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
    {
        return null; // 暂不实现Scope，和原AppLog对齐
        // return NullLoggerScope.Instance;
    }

    /// <summary>
    /// 是否启用指定级别。每次调用都动态读取 <see cref="AppLog.MinLevel"/>，
    /// 因此运行期修改日志级别会立即生效。
    /// </summary>
    public bool IsEnabled(LogLevel logLevel)
        => logLevel >= AppLog.MinLevel;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;
        if (formatter == null) return;

        string message = formatter(state, exception);
        string levelStr = AppLog.ParseLevel2String(logLevel);
        var sb = new StringBuilder();
        sb.Append($"[{DateTime.Now.ToString(DateFmt)}][{levelStr}][{_categoryName}]\t{message}");
        if (exception != null)
        {
            sb.AppendLine();
            sb.Append(exception.ToString());
        }

        string line = sb.ToString();
        lock (_lock)
        {
            try
            {
                Console.WriteLine(line);
            }
            catch
            {
                // 和原版一致：写入异常静默吞掉
            }
            try
            {
                _fileWriter?.WriteLine(line);
            }
            catch
            {
            }
        }
    }
}

/// <summary>
/// 扩展方法，方便在MEL的ILoggingBuilder注册本Provider
/// </summary>
public static class AppLogProviderExtensions
{
    /// <param name="builder"></param>
    /// <param name="minLevel">最低日志级别</param>
    /// <param name="logFilename">日志文件路径，传null不输出文件</param>
    /// <returns></returns>
    public static ILoggingBuilder AddAppLog(this ILoggingBuilder builder, LogLevel minLevel, string? logFilename = "oa_monitor.log")
    {
        builder.AddProvider(new AppLogProvider(minLevel, logFilename));
        return builder;
    }
}
