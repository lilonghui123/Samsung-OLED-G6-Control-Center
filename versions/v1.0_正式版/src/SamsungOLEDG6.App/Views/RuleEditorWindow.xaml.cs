using System.Windows;
using System.Windows.Input;
using SamsungOLEDG6.Core.Services;

namespace SamsungOLEDG6.App.Views;

public partial class RuleEditorWindow : Window
{
    private List<string> _profiles = new();

    public RuleEditorWindow(IEnumerable<string> processes, IEnumerable<MonitorProfile> profiles)
    {
        InitializeComponent();

        var processList = processes.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct().OrderBy(p => p).ToList();
        ProcessBox.ItemsSource = processList;
        if (processList.Count > 0) ProcessBox.SelectedIndex = 0;

        _profiles = profiles.Select(p => p.Name).ToList();
        ProfileBox.ItemsSource = profiles.ToList();
        if (_profiles.Count > 0) ProfileBox.SelectedIndex = 0;
    }

    public string SelectedProcess { get; private set; } = string.Empty;

    public string SelectedProfileId { get; private set; } = string.Empty;

    public string SelectedProfileName { get; private set; } = string.Empty;

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        var process = (ProcessBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(process))
        {
            ShowError("请输入或选择进程名，例如 game.exe。");
            return;
        }

        if (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) process = process[..^4];

        if (ProfileBox.SelectedItem is not MonitorProfile profile)
        {
            ShowError("请选择一个配置档案。");
            return;
        }

        SelectedProcess = process;
        SelectedProfileId = profile.Id;
        SelectedProfileName = profile.Name;
        DialogResult = true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnDragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
