using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OSRTT_WinUI3;
using OSRTT_WinUI3.ViewModels;

namespace OSRTT_WinUI3.Pages
{
    public sealed partial class SettingsPage : Page
    {
        public SettingsViewModel ViewModel { get; }

        public SettingsPage()
        {
            this.InitializeComponent();
            ViewModel = App.GetService<SettingsViewModel>();

            Loaded += (_, _) => LoadUiFromViewModel();
        }

        /// <summary>
        /// Populate all UI controls from the ViewModel's current values.
        /// </summary>
        private void LoadUiFromViewModel()
        {
            // General
            MinToTraySwitch.IsOn = ViewModel.MinToTray;
            UsbOutputSwitch.IsOn = ViewModel.UsbOutput;
            RunsBox.Value = ViewModel.Runs;

            // Theme
            ThemeCombo.ItemsSource = ViewModel.ThemeOptions;
            ThemeCombo.SelectedIndex = ViewModel.SelectedThemeIndex;
            LanguageCombo.ItemsSource = ViewModel.LanguageOptions;
            LanguageCombo.SelectedIndex = ViewModel.SelectedLanguageIndex;

            // Processing
            RtMethodCombo.ItemsSource = ViewModel.RtMethods;
            RtMethodCombo.SelectedItem = ViewModel.RtMethod;
            OsMethodCombo.ItemsSource = ViewModel.OsMethods;
            OsMethodCombo.SelectedItem = ViewModel.OsMethod;
            MovingAvgCombo.ItemsSource = ViewModel.MovingAverageSizes;
            MovingAvgCombo.SelectedItem = ViewModel.MovingAverageSize;
            GammaCorrectedSwitch.IsOn = ViewModel.GammaCorrected;
            FlickerCullingSwitch.IsOn = ViewModel.FlickerCulling;

            // Version
            VersionText.Text = $"V{ViewModel.SoftwareVersion}";
            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            if (ViewModel.SelectedLanguageIndex != 1)
            {
                SettingsTitle.Text = "Settings";
                SettingsSubtitle.Text = "Configure application preferences";
                GeneralExpander.Header = "General";
                AppearanceExpander.Header = "Appearance";
                ProcessingExpander.Header = "Processing";
                UpdatesExpander.Header = "Updates";
                AboutExpander.Header = "About";
                ThemeLabel.Text = "Theme";
                LanguageLabel.Text = "Language";
                RestartHintText.Text = "Theme and language changes apply when settings are saved.";
                MinToTraySwitch.Header = "Minimise to system tray";
                UsbOutputSwitch.Header = "Save USB output";
                SaveBtn.Content = "Save Settings";
                return;
            }

            SettingsTitle.Text = "设置";
            SettingsSubtitle.Text = "配置应用偏好";
            GeneralExpander.Header = "常规";
            AppearanceExpander.Header = "外观";
            ProcessingExpander.Header = "处理";
            UpdatesExpander.Header = "更新";
            AboutExpander.Header = "关于";
            ThemeLabel.Text = "主题";
            LanguageLabel.Text = "语言";
            RestartHintText.Text = "主题和语言设置保存后会立即应用到主界面。";
            MinToTraySwitch.Header = "最小化到系统托盘";
            UsbOutputSwitch.Header = "保存 USB 输出";
            SaveBtn.Content = "保存设置";
        }

        /// <summary>
        /// Save UI values back to ViewModel and persist.
        /// </summary>
        private void SaveBtn_Click(object sender, RoutedEventArgs e)
        {
            // General
            ViewModel.MinToTray = MinToTraySwitch.IsOn;
            ViewModel.UsbOutput = UsbOutputSwitch.IsOn;
            ViewModel.Runs = (int)RunsBox.Value;

            // Theme
            ViewModel.SelectedThemeIndex = ThemeCombo.SelectedIndex;
            ViewModel.SelectedLanguageIndex = LanguageCombo.SelectedIndex;
            ApplyLanguage();

            // Processing
            ViewModel.RtMethod = RtMethodCombo.SelectedItem as string ?? "Standard";
            ViewModel.OsMethod = OsMethodCombo.SelectedItem as string ?? "Standard";
            if (MovingAvgCombo.SelectedItem is int ma)
                ViewModel.MovingAverageSize = ma;
            ViewModel.GammaCorrected = GammaCorrectedSwitch.IsOn;
            ViewModel.FlickerCulling = FlickerCullingSwitch.IsOn;

            // Persist
            ViewModel.SaveSettingsCommand.Execute(null);

            // Apply theme
            ViewModel.ApplyThemeCommand.Execute(null);
            (App.MainWindow as MainWindow)?.ApplyUiSettings();

            SaveStatusText.Text = ViewModel.SelectedLanguageIndex == 1 ? "设置已保存！" : "Settings saved!";
            _ = System.Threading.Tasks.Task.Delay(3000).ContinueWith(_ =>
            {
                DispatcherQueue?.TryEnqueue(() => SaveStatusText.Text = "");
            });
        }

        private async void CheckUpdateBtn_Click(object sender, RoutedEventArgs e)
        {
            CheckUpdateBtn.IsEnabled = false;
            UpdateProgress.IsActive = true;
            UpdateProgress.Visibility = Visibility.Visible;

            await ViewModel.CheckForUpdatesCommand.ExecuteAsync(null);

            UpdateStatusText.Text = ViewModel.UpdateStatusText;
            DownloadBtn.Visibility = ViewModel.UpdateAvailable ? Visibility.Visible : Visibility.Collapsed;

            UpdateProgress.IsActive = false;
            UpdateProgress.Visibility = Visibility.Collapsed;
            CheckUpdateBtn.IsEnabled = true;
        }

        private async void DownloadBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(ViewModel.DownloadUrl))
            {
                await Windows.System.Launcher.LaunchUriAsync(new Uri(ViewModel.DownloadUrl));
            }
        }
    }
}
