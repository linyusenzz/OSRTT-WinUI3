using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Windows.UI;
using OSRTT_WinUI3.Pages;
using OSRTT_WinUI3.Services;
using OSRTT_WinUI3.ViewModels;

namespace OSRTT_WinUI3
{
    public sealed partial class MainWindow : Window
    {
        public MainViewModel ViewModel { get; }

        public MainWindow()
        {
            this.InitializeComponent();
            ViewModel = App.GetService<MainViewModel>();

            Title = "OSRTT - Open Source Response Time Tool";
            ExtendsContentIntoTitleBar = true;
            ApplyBackdrop();
            AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            ApplyUiSettings();

            // Navigate to home page on startup
            NavView.SelectedItem = NavHome;
            ContentFrame.Navigate(typeof(DashboardPage));

            // Check for updates on startup
            _ = ViewModel.CheckForUpdatesCommand.ExecuteAsync(null);
        }

        public void ApplyUiSettings()
        {
            var settings = App.GetService<SettingsService>().Settings;
            var theme = settings.ThemeIndex switch
            {
                1 => ElementTheme.Light,
                2 => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
            RootGrid.RequestedTheme = theme;
            NavView.RequestedTheme = theme;

            if (settings.LanguageIndex == 1)
            {
                NavHome.Content = "仪表盘";
                NavTestingHeader.Content = "测试";
                NavResponseTime.Content = "响应时间";
                NavGamma.Content = "Gamma 测试";
                NavInputLag.Content = "输入延迟";
                NavLiveView.Content = "实时视图";
                NavAnalysisHeader.Content = "分析";
                NavHeatmaps.Content = "热力图与图表";
                NavResults.Content = "结果查看器";
                SubtitleText.Text = "开源响应时间测试工具";
            }
            else
            {
                NavHome.Content = "Dashboard";
                NavTestingHeader.Content = "Testing";
                NavResponseTime.Content = "Response Time";
                NavGamma.Content = "Gamma Test";
                NavInputLag.Content = "Input Lag";
                NavLiveView.Content = "Live View";
                NavAnalysisHeader.Content = "Analysis";
                NavHeatmaps.Content = "Heatmaps & Graphs";
                NavResults.Content = "Results Viewer";
                SubtitleText.Text = "Open Source Response Time Tool";
            }
        }

        private void ApplyBackdrop()
        {
            SystemBackdrop = MicaController.IsSupported()
                ? new MicaBackdrop { Kind = MicaKind.BaseAlt }
                : new DesktopAcrylicBackdrop();
        }

        private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.IsSettingsSelected)
            {
                ContentFrame.Navigate(typeof(SettingsPage));
                return;
            }

            if (args.SelectedItem is NavigationViewItem item)
            {
                string tag = item.Tag?.ToString() ?? "";
                switch (tag)
                {
                    case "Home":
                        ContentFrame.Navigate(typeof(DashboardPage));
                        break;
                    case "ResponseTime":
                        ContentFrame.Navigate(typeof(ResponseTimePage));
                        break;
                    case "Gamma":
                        ContentFrame.Navigate(typeof(GammaPage));
                        break;
                    case "InputLag":
                        ContentFrame.Navigate(typeof(InputLagPage));
                        break;
                    case "LiveView":
                        ContentFrame.Navigate(typeof(LiveViewPage));
                        break;
                    case "Heatmaps":
                        ContentFrame.Navigate(typeof(HeatmapsPage));
                        break;
                    case "Results":
                        ContentFrame.Navigate(typeof(ResultsPage));
                        break;
                }
            }
        }
    }
}
