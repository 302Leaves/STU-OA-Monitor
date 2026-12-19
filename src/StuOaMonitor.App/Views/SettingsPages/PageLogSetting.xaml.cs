using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace StuOaMonitor.Views;

public partial class PageLogSetting : Page
{
    private readonly ILogger<PageLogSetting> _logger;

    /// <summary>
    /// ComboBox 守卫：保证初始化阶段触发的 SelectionChanged 被静默忽略
    /// </summary>
    private bool _isInitializing;

    public PageLogSetting()
    {
        InitializeComponent();

        _logger = AppLog.GetLogger<PageLogSetting>();

        InitLogLevels();
    }

    /// <summary>
    /// 初始化加载
    /// </summary>
    private void InitLogLevels()
    {
        _isInitializing = true;

        try
        {
            var options = new List<LogLevelOption>
            {
                new(LogLevel.Debug, "Debug"),
                new(LogLevel.Information, "Information"),
                new(LogLevel.Warning, "Warning"),
                new(LogLevel.Error, "Error"),
                new(LogLevel.Critical, "Critical"),
            };

            CmbLogLevel.ItemsSource = options;

            // 若 AppLog 暴露了当前最低等级，可改为读取实际值
            CmbLogLevel.SelectedItem = options.FirstOrDefault(o => o.Level == AppLog.MinLevel);
        }
        catch
        {
            // 静默处理
            ;
        }
        finally
        {
            _isInitializing = false;
        }
    }

    /// <summary>
    /// ComboBox 的回调函数
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void CmbLogLevel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;

        if (CmbLogLevel.SelectedItem is LogLevelOption option)
        {
            var oldLevel = AppLog.MinLevel;
            if (oldLevel == option.Level) return;   // 无变化直接返回，避免重复写配置

            // 先记录（此时还是旧级别，若旧级别允许 Information 就能看到）
            _logger.LogInformation("日志等级切换：{Old} -> {New}",
                AppLog.ParseLevel2String(oldLevel),
                AppLog.ParseLevel2String(option.Level));

            // ✅ 立即生效：修改全局静态级别
            AppLog.MinLevel = option.Level;

            // 持久化到 config.json
            try
            {
                var cfg = Config.Load();
                Config.SetString(cfg, "log_level", AppLog.ParseLevel2String(option.Level));
                Config.Save(cfg);
                _logger.LogInformation("日志等级已设置为 {Level}", option.Level);
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"保存 log_level 配置失败：{ex.Message}");
            }
        }
    }

    private void BtnOpenLogFile_Click(object sender, RoutedEventArgs e)
    {
        var path = AppLog.LogFilePath;

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            MessageBox.Show("日志文件尚未生成。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        OpenInShell(path);
    }

    private static void OpenInShell(string path)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    private sealed class LogLevelOption
    {
        public LogLevel Level { get; }
        public string Display { get; }

        public LogLevelOption(LogLevel level, string display)
        {
            Level = level;
            Display = display;
        }
    }
}
