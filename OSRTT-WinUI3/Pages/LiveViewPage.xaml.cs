using System;
using System.Linq;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OSRTT_WinUI3.Services;
using OSRTT_WinUI3.ViewModels;
using ScottPlot;

namespace OSRTT_WinUI3.Pages
{
    public sealed partial class LiveViewPage : Page
    {
        public LiveViewViewModel ViewModel { get; }
        private readonly DispatcherQueue _dispatcher;
        private ScottPlot.Plottables.Scatter? _scatter;
        private int _updateThrottle;

        public LiveViewPage()
        {
            this.InitializeComponent();
            ViewModel = App.GetService<LiveViewViewModel>();
            DataContext = ViewModel;
            _dispatcher = DispatcherQueue.GetForCurrentThread();

            SetupChart();
            UpdateButtonStates();

            ViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ViewModel.IsLiveViewActive) ||
                    e.PropertyName == nameof(ViewModel.IsDeviceConnected))
                {
                    _dispatcher.TryEnqueue(UpdateButtonStates);
                }
            };

            ViewModel.ChartDataUpdated += OnChartDataUpdated;

            Unloaded += (_, _) =>
            {
                ViewModel.ChartDataUpdated -= OnChartDataUpdated;
                if (ViewModel.IsLiveViewActive) ViewModel.StopLiveView();
            };
        }

        private void SetupChart()
        {
            var plot = LiveChart.Plot;
            ChartThemeService.ApplyToPlot(plot);
            plot.Title("Light Level Over Time");
            plot.XLabel("Time (s)");
            plot.YLabel("Light Level");
            plot.Axes.SetLimitsY(0, 70000);

            LiveChart.Refresh();
        }

        private void OnChartDataUpdated()
        {
            // Throttle UI updates: refresh chart every 5 samples
            if (++_updateThrottle % 5 != 0)
            {
                // Still update the numeric displays every sample
                _dispatcher.TryEnqueue(() =>
                {
                    LuxValue.Text = ViewModel.CurrentLightLevel.ToString("N0");
                    RgbValue.Text = ViewModel.CurrentRgbValue.ToString();
                    SampleRateValue.Text = $"{ViewModel.SamplesPerSecond:N0}";
                    DurationText.Text = $"Duration: {ViewModel.Duration:F1}s";
                });
                return;
            }

            _dispatcher.TryEnqueue(() =>
            {
                try
                {
                    var times = ViewModel.TimeValues.ToArray();
                    var lights = ViewModel.LightValues.ToArray();

                    if (times.Length < 2) return;

                    var plot = LiveChart.Plot;

                    // Remove old scatter and add new data
                    if (_scatter != null)
                    {
                        plot.Remove(_scatter);
                    }

                    _scatter = plot.Add.Scatter(times, lights);
                    _scatter.LineWidth = 1.5f;
                    _scatter.MarkerSize = 0f;
                    _scatter.Color = ScottPlot.Colors.Blue;

                    // Auto-fit X axis to visible data
                    double xMin = times.First();
                    double xMax = times.Last();
                    plot.Axes.SetLimitsX(xMin, xMax);

                    LiveChart.Refresh();

                    // Update numeric displays
                    LuxValue.Text = ViewModel.CurrentLightLevel.ToString("N0");
                    RgbValue.Text = ViewModel.CurrentRgbValue.ToString();
                    SampleRateValue.Text = $"{ViewModel.SamplesPerSecond:N0}";
                    DurationText.Text = $"Duration: {ViewModel.Duration:F1}s";
                }
                catch
                {
                    // Chart update failed silently; may happen during rapid resize
                }
            });
        }

        private void UpdateButtonStates()
        {
            bool connected = ViewModel.IsDeviceConnected;
            bool active = ViewModel.IsLiveViewActive;

            ToggleLiveBtn.IsEnabled = connected || active;
            ToggleLiveBtn.Content = active ? "Stop Live View" : "Start Live View";

            if (active)
            {
                StatusInfoBar.Severity = InfoBarSeverity.Success;
                StatusInfoBar.Title = "Live";
                StatusInfoBar.Message = "Receiving real-time sensor data";
            }
            else if (connected)
            {
                StatusInfoBar.Severity = InfoBarSeverity.Informational;
                StatusInfoBar.Title = "Device Connected";
                StatusInfoBar.Message = "Press Start to begin live view";
            }
            else
            {
                StatusInfoBar.Severity = InfoBarSeverity.Warning;
                StatusInfoBar.Title = "Not Connected";
                StatusInfoBar.Message = "Connect device to enable live view";
            }
        }

        private void ToggleLiveBtn_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel.IsLiveViewActive)
            {
                ViewModel.StopLiveView();
            }
            else
            {
                ViewModel.StartLiveView();
            }
        }
    }
}
