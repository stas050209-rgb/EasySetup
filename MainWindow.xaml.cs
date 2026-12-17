using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace EasySetup;

public partial class MainWindow : Window
{
    private Process? _currentProcess;
    private bool _isInstalling;

    public MainWindow()
    {
        InitializeComponent();
        CheckSystem();
        UpdateSelectedCount();
        AddLog("EasySetup запущен.");
        AddLog("Выберите программы и нажмите «Установить выбранное».");
    }

    private void CheckSystem()
    {
        bool isWin11 = Environment.OSVersion.Version.Build >= 22000;
        SystemStatus.Text = isWin11 ? "Windows 11" : "Требуется Windows 11";
        if (!isWin11)
        {
            SystemStatus.Background = System.Windows.Media.Brushes.DarkRed;
            AddLog("ВНИМАНИЕ: программа рассчитана на Windows 11.");
        }

        if (!IsWingetAvailable())
            AddLog("Не найден winget. Установите/обновите «Установщик приложений» (App Installer) из Microsoft Store.");
        else
            AddLog("Windows Package Manager (winget) найден.");
    }

    private static bool IsWingetAvailable()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "winget",
                Arguments = "--version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (p is null) return false;
            p.WaitForExit(4000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    private IEnumerable<CheckBox> GetCheckBoxes(DependencyObject parent)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is CheckBox cb)
                yield return cb;
            foreach (var nested in GetCheckBoxes(child))
                yield return nested;
        }
    }

    private List<CheckBox> AllApps() => GetCheckBoxes(AppsPanel).ToList();

    private void UpdateSelectedCount()
    {
        int count = AllApps().Count(c => c.IsChecked == true);
        SelectedCount.Text = $"Выбрано программ: {count}";
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (AppsPanel is null) return;
        string query = SearchBox.Text.Trim();
        foreach (var cb in AllApps())
        {
            bool match = string.IsNullOrWhiteSpace(query) ||
                         cb.Content?.ToString()?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
            cb.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cb in AllApps())
            if (cb.Visibility == Visibility.Visible) cb.IsChecked = true;
        UpdateSelectedCount();
    }

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cb in AllApps()) cb.IsChecked = false;
        UpdateSelectedCount();
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (_isInstalling) return;
        var selected = AllApps().Where(c => c.IsChecked == true).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Сначала выберите хотя бы одну программу.", "EasySetup",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!IsWingetAvailable())
        {
            MessageBox.Show("Не найден winget.\nОткройте Microsoft Store и установите или обновите приложение «Установщик приложений» (App Installer).",
                "Не найден winget", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _isInstalling = true;
        InstallButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        InstallProgress.Value = 0;
        int completed = 0;

        try
        {
            foreach (var app in selected)
            {
                if (!_isInstalling) break;
                string name = app.Content?.ToString() ?? "Программа";
                string id = app.Tag?.ToString() ?? "";
                ProgressLabel.Text = $"Установка: {name}";
                AddLog($"\n--- {name} ({id}) ---");

                int result = await RunWingetInstallAsync(id);
                completed++;
                InstallProgress.Value = completed * 100.0 / selected.Count;

                if (result == 0)
                    AddLog($"Установка завершена: {name}");
                else
                    AddLog($"Не удалось установить {name}. Код завершения: {result}");
            }

            ProgressLabel.Text = _isInstalling ? "Готово" : "Остановлено";
            AddLog(_isInstalling ? "Обработка списка завершена." : "Установка остановлена пользователем.");
        }
        catch (Exception ex)
        {
            AddLog("Ошибка: " + ex.Message);
            ProgressLabel.Text = "Ошибка";
        }
        finally
        {
            _isInstalling = false;
            InstallButton.IsEnabled = true;
            StopButton.IsEnabled = false;
        }
    }

    private async Task<int> RunWingetInstallAsync(string packageId)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "winget",
            Arguments = $"install --id \"{packageId}\" --exact --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        _currentProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _currentProcess.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                Dispatcher.Invoke(() => AddLog(e.Data));
        };
        _currentProcess.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                Dispatcher.Invoke(() => AddLog(e.Data));
        };

        _currentProcess.Start();
        _currentProcess.BeginOutputReadLine();
        _currentProcess.BeginErrorReadLine();
        await _currentProcess.WaitForExitAsync();
        int code = _currentProcess.ExitCode;
        _currentProcess.Dispose();
        _currentProcess = null;
        return code;
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        _isInstalling = false;
        try
        {
            if (_currentProcess is { HasExited: false })
                _currentProcess.Kill(true);
        }
        catch { }
        AddLog("Получена команда остановки...");
    }

    private void AddLog(string message)
    {
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        LogBox.ScrollToEnd();
    }
}
