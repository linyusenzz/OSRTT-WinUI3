using System;
using System.Collections.Generic;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using OSRTT_WinUI3.Models;
using OSRTT_WinUI3.ViewModels;

namespace OSRTT_WinUI3.Pages
{
    public sealed partial class HeatmapsPage : Page
    {
        private readonly HeatmapViewModel _vm;
        private readonly ResultsViewModel _resultsVm;
        private readonly DispatcherQueue _dispatcher;

        // Cell size constants
        private const double HeaderSize = 44;
        private const double CellSize   = 56;

        public HeatmapsPage()
        {
            this.InitializeComponent();
            _vm        = App.GetService<HeatmapViewModel>();
            _resultsVm = App.GetService<ResultsViewModel>();
            _dispatcher = DispatcherQueue.GetForCurrentThread();

            // Rebuild when ViewModel data changes
            _vm.GridChanged += () => _dispatcher.TryEnqueue(RenderGrid);

            // Auto-load from ResultsViewModel if it already has data
            _resultsVm.ResultsChanged += OnResultsChanged;

            Loaded += (_, _) => OnResultsChanged();
        }

        // ── Sync data from ResultsViewModel ─────────────────────────────────
        private void OnResultsChanged()
        {
            if (_resultsVm.Results.Count == 0) return;
            var list = new List<ProcessedResult>(_resultsVm.Results);
            _vm.SetData(list);
            _dispatcher.TryEnqueue(() =>
            {
                StatusInfoBar.Severity = InfoBarSeverity.Success;
                StatusInfoBar.Title    = "数据已加载";
                StatusInfoBar.Message  = _vm.StatusMessage;
            });
        }

        // ── Metric buttons ───────────────────────────────────────────────────
        private void MetricBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tag)
            {
                _vm.SetMetricCommand.Execute(tag);
                // Highlight active button
                foreach (var b in new[] { BtnPerceived, BtnOvershoot, BtnVrr })
                    b.Style = (Style)Application.Current.Resources["MetricChoiceButtonStyle"];
                btn.Style = (Style)Application.Current.Resources["SelectedMetricChoiceButtonStyle"];
            }
        }

        // ── Grid renderer ────────────────────────────────────────────────────
        // Matches original drawTable() + DataGridView approach.
        // Row header = StartingRGB, Column header = EndRGB
        private void RenderGrid()
        {
            HeatmapGrid.Children.Clear();
            HeatmapGrid.RowDefinitions.Clear();
            HeatmapGrid.ColumnDefinitions.Clear();

            var rgb = _vm.RgbLevels;
            int n   = rgb.Count;
            if (n == 0 || !_vm.HasData) return;

            // Row 0 = col headers, rows 1..n = data rows
            // Col 0 = row headers, cols 1..n = data cols
            HeatmapGrid.RowDefinitions.Add(NewRowDef(HeaderSize));
            for (int i = 0; i < n; i++)
                HeatmapGrid.RowDefinitions.Add(NewRowDef(CellSize));

            HeatmapGrid.ColumnDefinitions.Add(NewColDef(HeaderSize));
            for (int i = 0; i < n; i++)
                HeatmapGrid.ColumnDefinitions.Add(NewColDef(CellSize));

            // Corner (empty)
            AddLabel(HeatmapGrid, "From \\ To", 0, 0, isHeader: true);

            // Column headers (EndRGB)
            for (int c = 0; c < n; c++)
                AddLabel(HeatmapGrid, rgb[c].ToString(), 0, c + 1, isHeader: true);

            // Row headers + cells
            for (int r = 0; r < n; r++)
            {
                AddLabel(HeatmapGrid, rgb[r].ToString(), r + 1, 0, isHeader: true);

                for (int c = 0; c < n; c++)
                {
                    if (c == r)
                    {
                        // Diagonal — same value, no transition
                        AddDiagonalCell(HeatmapGrid, r + 1, c + 1);
                        continue;
                    }

                    var cell = _vm.Grid[r, c];
                    AddCell(HeatmapGrid, cell, r + 1, c + 1);
                }
            }
        }

        // ── Helper methods ───────────────────────────────────────────────────

        private static RowDefinition NewRowDef(double h) =>
            new() { Height = new GridLength(h) };

        private static ColumnDefinition NewColDef(double w) =>
            new() { Width = new GridLength(w) };

        private static void AddLabel(Grid grid, string text, int row, int col, bool isHeader)
        {
            var tb = new TextBlock
            {
                Text                = text,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center,
                FontSize            = isHeader ? 11 : 13,
                FontWeight          = isHeader
                    ? Microsoft.UI.Text.FontWeights.SemiBold
                    : Microsoft.UI.Text.FontWeights.Normal
            };
            Grid.SetRow(tb, row);
            Grid.SetColumn(tb, col);
            grid.Children.Add(tb);
        }

        private static void AddDiagonalCell(Grid grid, int row, int col)
        {
            var b = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
                CornerRadius = new CornerRadius(4),
                Margin     = new Thickness(1)
            };
            Grid.SetRow(b, row);
            Grid.SetColumn(b, col);
            grid.Children.Add(b);
        }

        private static void AddCell(Grid grid, HeatmapCell cell, int row, int col)
        {
            Color bg = cell.Colour switch
            {
                "Green"  => Color.FromArgb(180, 76, 175, 80),
                "Orange" => Color.FromArgb(180, 255, 152, 0),
                "Red"    => Color.FromArgb(180, 244, 67, 54),
                _        => Color.FromArgb(30, 128, 128, 128)
            };

            var border = new Border
            {
                Background    = new SolidColorBrush(bg),
                CornerRadius  = new CornerRadius(3),
                Margin        = new Thickness(1)
            };
            var tb = new TextBlock
            {
                Text                = cell.Label,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center,
                FontSize            = 12,
                FontWeight          = Microsoft.UI.Text.FontWeights.SemiBold
            };
            border.Child = tb;

            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
        }
    }
}
