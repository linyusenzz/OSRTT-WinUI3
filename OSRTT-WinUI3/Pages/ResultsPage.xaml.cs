using System;
using System.Linq;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OSRTT_WinUI3.Services;
using OSRTT_WinUI3.ViewModels;
using ScottPlot;

namespace OSRTT_WinUI3.Pages
{
    public sealed partial class ResultsPage : Page
    {
        public ResultsViewModel ViewModel { get; }
        private string _currentChartMode = "complete";
        private readonly DispatcherQueue _dispatcher;

        public ResultsPage()
        {
            this.InitializeComponent();
            ViewModel = App.GetService<ResultsViewModel>();
            DataContext = ViewModel;
            _dispatcher = DispatcherQueue.GetForCurrentThread();

            ChartThemeService.ApplyTheme(ChartControl, ActualTheme);
            RadioComplete.IsChecked = true;

            // Redraw chart whenever results change (new test or disk load)
            ViewModel.ResultsChanged += () => _dispatcher.TryEnqueue(DrawChart);

            Loaded += async (s, e) =>
            {
                try
                {
                    await ViewModel.LoadRunListCommand.ExecuteAsync(null);
                    if (ViewModel.Results.Count > 0)
                        DrawChart();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"LoadRunList error: {ex.Message}");
                }
            };
        }

        // ── Chart drawing ────────────────────────────────────────────────────
        private void DrawChart()
        {
            if (ChartControl == null || ViewModel == null) return;

            var plot = ChartControl.Plot;
            plot.Clear();
            ChartThemeService.ApplyToPlot(plot, ActualTheme);

            var results = ViewModel.Results.ToList();
            if (results.Count == 0)
            {
                ChartControl.Refresh();
                return;
            }

            int n = results.Count;
            double[] xs = Enumerable.Range(0, n).Select(i => (double)i).ToArray();

            double[] irt = results.Select(r => r.InitTime).ToArray();
            double[] prt = results.Select(r => r.PerTime).ToArray();
            double[] crt = results.Select(r => r.CompTime).ToArray();

            // Always draw all three; highlight the selected one.
            AddResponseSeries(xs, crt, "complete", "#4CAF50", "CRT");
            AddResponseSeries(xs, prt, "perceived", "#FF9800", "PRT");
            AddResponseSeries(xs, irt, "initial", "#2196F3", "IRT");

            // Custom X tick labels: "0→51", "51→102", etc.
            var tickGen = new ScottPlot.TickGenerators.NumericManual();
            int step = Math.Max(1, n / 15); // show at most ~15 labels
            for (int i = 0; i < n; i += step)
                tickGen.AddMajor(i, $"{results[i].StartingRGB}→{results[i].EndRGB}");
            plot.Axes.Bottom.TickGenerator = tickGen;
            plot.Axes.Bottom.TickLabelStyle.FontSize = 10;
            plot.Axes.Bottom.TickLabelStyle.Rotation = -45;

            plot.Axes.Left.Label.Text = "Time (ms)";
            plot.HideLegend();

            ChartControl.Refresh();
        }

        private void AddResponseSeries(double[] xs, double[] ys, string mode, string colorHex, string legendText)
        {
            var scatter = ChartControl.Plot.Add.Scatter(xs, ys);
            bool isSelected = _currentChartMode == mode;

            scatter.Color = ScottPlot.Color.FromHex(colorHex);
            scatter.LineWidth = isSelected ? 2.5f : 1f;
            scatter.MarkerSize = isSelected ? 6 : 4;
            scatter.LegendText = legendText;
        }

        private void ChartMode_Changed(object sender, RoutedEventArgs e)
        {
            if (ChartControl == null || ViewModel == null) return;

            _currentChartMode = (sender as RadioButton)?.Tag as string ?? "complete";

            DrawChart();
        }

        private async void RunSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (RunSelector.SelectedIndex >= 0 && RunSelector.SelectedIndex < ViewModel.ResultRuns.Count)
                {
                    await ViewModel.SelectRunByIndexAsync(RunSelector.SelectedIndex);
                    DrawChart();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RunSelector error: {ex.Message}");
            }
        }

        private void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _ = ViewModel.LoadRunListCommand.ExecuteAsync(null);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Refresh error: {ex.Message}");
            }
        }

        private async void ExportBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (ViewModel.Results.Count == 0) return;
                await ViewModel.ExportCsvCommand.ExecuteAsync(null);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Export error: {ex.Message}");
            }
        }

        private async void ImportRawBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (App.MainWindow is null) return;

                var picker = new Windows.Storage.Pickers.FileOpenPicker();
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                picker.ViewMode = Windows.Storage.Pickers.PickerViewMode.List;
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
                picker.FileTypeFilter.Add(".csv");

                var file = await picker.PickSingleFileAsync();
                if (file == null) return;

                ViewModel.LoadImportedRaw(file.Path);
                DrawChart();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Import error: {ex.Message}");
            }
        }
    }
}
