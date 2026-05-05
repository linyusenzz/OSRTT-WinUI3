using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OSRTT_WinUI3.Models;

namespace OSRTT_WinUI3.ViewModels
{
    /// <summary>
    /// Backs the heatmap/table view.
    /// Mirrors the original Heatmaps.cs drawTable() logic: builds an N×N grid
    /// where rows and columns are the RGB grey-level values.
    /// </summary>
    public partial class HeatmapViewModel : ObservableObject
    {
        // ── Observable state ────────────────────────────────────────────────────
        [ObservableProperty] private bool _hasData;
        [ObservableProperty] private string _metricType = "perceived"; // original default RT heatmap
        [ObservableProperty] private string _statusMessage = "Run a test or load results to view heatmaps.";

        // ── Raw data ─────────────────────────────────────────────────────────
        private List<ProcessedResult> _results = new();
        private List<int> _rgbLevels = new() { 0, 51, 102, 153, 204, 255 };

        // ── Grid output (consumed by page code-behind) ───────────────────────
        public HeatmapCell[,] Grid { get; private set; } = new HeatmapCell[0, 0];
        public List<int> RgbLevels => _rgbLevels;

        /// <summary>Fired after Grid is rebuilt so the page can redraw.</summary>
        public event Action? GridChanged;

        // ── Colour thresholds (matches original colourKey defaults) ──────────
        // InitTime / PerTime / CompTime  — green < 2, orange < 14, red >= 28
        // Overshoot%                     — green < 5, orange < 15, red >= 25
        // VRR                            — inverted (higher = better)
        private static readonly (double green, double orange, double red) _rtThresh   = (2, 14, 28);
        private static readonly (double green, double orange, double red) _osThresh   = (5, 15, 25);
        private static readonly (double green, double orange, double red) _vrrThresh  = (75, 50, 25);

        // ── Public API ───────────────────────────────────────────────────────

        public void SetData(List<ProcessedResult> results, List<int>? rgbLevels = null)
        {
            _results = results ?? new List<ProcessedResult>();
            if (rgbLevels != null && rgbLevels.Count >= 2)
                _rgbLevels = rgbLevels;

            HasData = _results.Count > 0;
            StatusMessage = HasData
                ? $"{_results.Count} transitions loaded"
                : "No data — run a test first.";

            Rebuild();
        }

        [RelayCommand]
        private void SetMetric(string metric)
        {
            MetricType = metric;
            Rebuild();
        }

        // ── Grid builder — mirrors original drawTable() ──────────────────────
        private void Rebuild()
        {
            int n = _rgbLevels.Count;
            var grid = new HeatmapCell[n, n];

            // Initialise all cells as empty
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                    grid[r, c] = new HeatmapCell { Row = r, Col = c };

            foreach (var res in _results)
            {
                double value = GetValue(res);

                // Determine which cell this transition belongs to
                int row = _rgbLevels.IndexOf(res.StartingRGB);
                int col = _rgbLevels.IndexOf(res.EndRGB);

                if (row >= 0 && row < n && col >= 0 && col < n)
                {
                    grid[row, col] = new HeatmapCell
                    {
                        Row    = row,
                        Col    = col,
                        Value  = value,
                        Label  = value == 0 ? "—" : value.ToString("F1"),
                        Colour = ColourFor(value)
                    };
                }
            }

            Grid = grid;
            GridChanged?.Invoke();
        }

        private double GetValue(ProcessedResult r) => MetricType switch
        {
            "initial"   => r.InitTime,
            "perceived" => r.PerTime,
            "overshoot" => r.Overshoot,
            "vrr"       => r.VisualResponseRating,
            _           => r.CompTime
        };

        // Returns "Green" / "Orange" / "Red" / "Empty"
        private string ColourFor(double value)
        {
            if (value == 0) return "Empty";
            var (green, orange, red) = MetricType switch
            {
                "overshoot" => _osThresh,
                "vrr"       => _vrrThresh,
                _           => _rtThresh
            };

            if (MetricType == "vrr")
                return value >= green ? "Green" : value >= orange ? "Orange" : "Red";

            return value <= green ? "Green" : value <= orange ? "Orange" : "Red";
        }
    }

    public class HeatmapCell
    {
        public int    Row    { get; set; }
        public int    Col    { get; set; }
        public double Value  { get; set; }
        public string Label  { get; set; } = "—";
        public string Colour { get; set; } = "Empty"; // Green / Orange / Red / Empty
    }
}
