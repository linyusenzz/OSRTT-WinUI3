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
    public sealed partial class GammaPage : Page
    {
        public GammaViewModel ViewModel { get; }
        private readonly SerialPortService _serialPort;
        private readonly DispatcherQueue _dispatcher;

        public GammaPage()
        {
            this.InitializeComponent();
            ViewModel = App.GetService<GammaViewModel>();
            _serialPort = App.GetService<SerialPortService>();
            _dispatcher = DispatcherQueue.GetForCurrentThread();

            SetupChart();

            // Subscribe to connection state
            _serialPort.DeviceConnected += (_, _) =>
            {
                _dispatcher.TryEnqueue(() => UpdateButtonState(true));
            };
            _serialPort.DeviceDisconnected += (_, _) =>
            {
                _dispatcher.TryEnqueue(() => UpdateButtonState(false));
            };
            _serialPort.ErrorOccurred += (_, err) =>
            {
                _dispatcher.TryEnqueue(() =>
                {
                    StatusInfoBar.Severity = InfoBarSeverity.Error;
                    StatusInfoBar.Title = "Error";
                    StatusInfoBar.Message = err;
                });
            };

            UpdateButtonState(_serialPort.IsConnected);

            ActualThemeChanged += (_, _) =>
            {
                _dispatcher.TryEnqueue(UpdateChart);
            };

            // Update chart when gamma table is loaded
            ViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ViewModel.GammaTable))
                {
                    _dispatcher.TryEnqueue(UpdateChart);
                }
            };
        }

        private void SetupChart()
        {
            var plot = GammaChart.Plot;
            ChartThemeService.ApplyToPlot(plot, ActualTheme);
            plot.Title("Gamma Curve");
            plot.XLabel("RGB Value");
            plot.YLabel("Light Level");
            plot.Axes.SetLimits(0, 255, 0, 70000);
            GammaChart.Refresh();
        }

        private void UpdateChart()
        {
            var table = ViewModel.GammaTable;
            if (table == null || table.Count == 0)
            {
                GammaChart.Plot.Clear();
                SetupChart();
                GammaChart.Refresh();
                return;
            }

            var plot = GammaChart.Plot;
            plot.Clear();
            ChartThemeService.ApplyToPlot(plot, ActualTheme);

            double[] rgb = table.Select(g => (double)g.RGB).ToArray();
            double[] light = table.Select(g => (double)g.LightLevel).ToArray();

            var scatter = plot.Add.Scatter(rgb, light);
            scatter.LineWidth = 2.5f;
            scatter.MarkerSize = 5f;
            scatter.Color = ChartThemeService.DataSeriesColor(ActualTheme);
            scatter.LineStyle.Pattern = LinePattern.Solid;

            // Add ideal gamma 2.2 curve for reference
            double[] idealRgb = Enumerable.Range(0, 256).Select(i => (double)i).ToArray();
            double[] idealLight = idealRgb.Select(r => Math.Pow(r / 255.0, 2.2) * 65535.0).ToArray();
            var ideal = plot.Add.Scatter(idealRgb, idealLight);
            ideal.LineWidth = 1.5f;
            ideal.MarkerSize = 0f;
            ideal.Color = ChartThemeService.ReferenceSeriesColorFor(ActualTheme);
            ideal.LineStyle.Pattern = LinePattern.Dashed;

            plot.Title("Gamma Curve");
            plot.XLabel("RGB Value");
            plot.YLabel("Light Level");
            plot.Axes.SetLimits(0, 255, 0, 70000);

            GammaChart.Refresh();

            // Update results text
            GammaValue.Text = table.Count.ToString();
            DataPoints.Text = table.Count.ToString();

            // Show data table
            GammaTableExpander.Visibility = Visibility.Visible;

            StatusInfoBar.Severity = InfoBarSeverity.Success;
            StatusInfoBar.Title = "Gamma Data Loaded";
            StatusInfoBar.Message = $"{table.Count} data points plotted";
        }

        private void UpdateButtonState(bool connected)
        {
            StartGammaBtn.IsEnabled = connected;

            if (!connected)
            {
                StatusInfoBar.Severity = InfoBarSeverity.Warning;
                StatusInfoBar.Title = "Not Connected";
                StatusInfoBar.Message = "Connect device to enable gamma test";
            }
        }

        private void StartGammaBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!_serialPort.IsConnected)
            {
                StatusInfoBar.Severity = InfoBarSeverity.Warning;
                StatusInfoBar.Title = "Not Connected";
                StatusInfoBar.Message = "Connect device before starting gamma test";
                return;
            }

            // Send gamma test command
            _serialPort.SendCommand("G");

            StartGammaBtn.IsEnabled = false;
            GammaProgress.IsActive = true;
            GammaProgress.Visibility = Visibility.Visible;

            StatusInfoBar.Severity = InfoBarSeverity.Informational;
            StatusInfoBar.Title = "Running";
            StatusInfoBar.Message = "Gamma test in progress...";

            // Gamma data will arrive via serial and be handled by the ViewModel
        }
    }
}
