using System.Windows.Controls;

namespace StuOaMonitor.Views;

public partial class SettingsView : UserControl
{
    private OaService? _service;
    private string? _initialDate;

    public SettingsView()
    {
        InitializeComponent();
        // NavList.SelectedIndex = 0;   // 默认选中第一项，触发导航

        // 注意：不在构造函数里 NavList.SelectedIndex = 0，
        // 因为 _service 还没注入，触发导航会 NullReferenceException。
    }

    /// <summary>
    /// 由 MainWindow 构造完成后调用，注入依赖并触发默认导航。
    /// </summary>
    public void Initialize(OaService service, string? initialDate)
    {
        _service = service;
        _initialDate = initialDate;
        NavList.SelectedIndex = 0;   // 此时依赖就绪，触发 OnNavSelectionChanged 安全
    }

    private void OnNavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NavList.SelectedItem is not ListBoxItem item) return;
        if (_service == null) return;  // 依赖未注入时忽略（初始化前不会执行到这里）

        switch (item.Tag as string)
        {
            case "fetch":
                MainFrame.Navigate(new PageFetchTime(_service, _initialDate));
                break;
            case "window":
                MainFrame.Navigate(new PageWindowSetting());
                break;
            case "log":
                MainFrame.Navigate(new PageLogSetting());
                break;
        }
    }
}
