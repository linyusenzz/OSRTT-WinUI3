using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OSRTT_WinUI3.Models;
using OSRTT_WinUI3.Services;

namespace OSRTT_WinUI3.ViewModels
{
    public partial class ResultsViewModel : ObservableObject
    {
        private readonly ResultsService _resultsService;

        [ObservableProperty]
        private ObservableCollection<string> _resultRuns = new();

        [ObservableProperty]
        private string? _selectedRun;

        [ObservableProperty]
        private ObservableCollection<ProcessedResult> _results = new();

        /// <summary>Raw ADC samples from the last test; used for waveform chart display.</summary>
        public List<RawResultData> RawResults { get; private set; } = new();

        [ObservableProperty]
        private string _statusTitle = "No Results";

        [ObservableProperty]
        private string _statusMessage = "Load results to get started.";

        [ObservableProperty]
        private string _averageAllTransitions = "N/A";

        [ObservableProperty]
        private string _averageGtg = "N/A";

        [ObservableProperty]
        private string _averageOvershoot = "N/A";

        [ObservableProperty]
        private string _averageVrr = "N/A";

        [ObservableProperty]
        private bool _isLoading;

        private List<TestRunSummary> _summaries = new();

        /// <summary>
        /// Fired when the Results collection changes so the page can update charts.
        /// </summary>
        public event Action? ResultsChanged;

        public event Action<string, List<ProcessedResult>, List<RawResultData>>? ImportedRawLoaded;

        /// <summary>
        /// Load results directly from memory after a completed test (no disk round-trip needed).
        /// </summary>
        public void LoadDirectResults(List<ProcessedResult> results, string runLabel = "Latest Test",
                                      List<RawResultData>? rawResults = null)
        {
            Results.Clear();
            foreach (var r in results) Results.Add(r);
            RawResults = rawResults ?? new List<RawResultData>();

            var compTimes = results.Select(r => r.CompTime).Where(t => t > 0).ToList();
            AverageAllTransitions = compTimes.Any() ? $"{compTimes.Average():F2}ms" : "N/A";

            var perTimes = results.Select(r => r.PerTime).Where(t => t > 0).ToList();
            AverageGtg = perTimes.Any() ? $"{perTimes.Average():F2}ms" : "N/A";

            var os = results.Select(r => r.Overshoot).Where(o => o != 0).ToList();
            AverageOvershoot = os.Any() ? $"{os.Average():F1}%" : "0%";

            var vrr = results.Select(r => r.VisualResponseRating).Where(v => v > 0).ToList();
            AverageVrr = vrr.Any() ? $"{vrr.Average():F1}" : "N/A";

            StatusTitle = runLabel;
            StatusMessage = $"{results.Count} transitions loaded";
        }

        public ResultsViewModel(ResultsService resultsService)
        {
            _resultsService = resultsService;
            Results.CollectionChanged += (_, _) => ResultsChanged?.Invoke();
        }

        [RelayCommand]
        public async Task LoadRunListAsync()
        {
            IsLoading = true;
            try
            {
                _summaries = await Task.Run(() => _resultsService.LoadResultSummaries());
                ResultRuns.Clear();
                foreach (var s in _summaries)
                {
                    ResultRuns.Add($"{s.DateAndTime} - {s.MonitorName} ({s.ResultCount} results)");
                }
                StatusTitle = $"{_summaries.Count} Test Runs Found";
                StatusMessage = _summaries.Count > 0
                    ? "Select a test run to view details."
                    : "No saved results found. Run a test first.";
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>
        /// Load a specific run by its index in the ResultRuns list.
        /// Called from the page code-behind.
        /// </summary>
        public async Task SelectRunByIndexAsync(int index)
        {
            if (index < 0 || index >= _summaries.Count) return;
            await LoadResultDetailAsync(_summaries[index]);
        }

        /// <summary>
        /// Build CSV content from current results.
        /// </summary>
        public string BuildCsvContent()
        {
            var csv = new System.Text.StringBuilder();
            csv.AppendLine("StartRGB,EndRGB,InitTime,PerTime,CompTime,Overshoot,Visual Response Rating");
            foreach (var r in Results)
            {
                csv.AppendLine($"{r.StartingRGB},{r.EndRGB},{r.InitTime:F2},{r.PerTime:F2},{r.CompTime:F2},{r.Overshoot:F1},{r.VisualResponseRating:F1}");
            }
            return csv.ToString();
        }

        [RelayCommand]
        public async Task ExportCsvAsync()
        {
            if (_summaries.Count == 0 || Results.Count == 0) return;

            var text = BuildCsvContent();
            try
            {
                // Copy to clipboard as a fallback
                Windows.ApplicationModel.DataTransfer.DataPackage package = new();
                package.SetText(text);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
                StatusMessage = $"CSV copied to clipboard ({Results.Count} rows)";
            }
            catch
            {
                StatusMessage = "Export failed";
            }

            await Task.CompletedTask;
        }

        /// <summary>
        /// Export CSV to a file using the provided path (from SaveFilePicker).
        /// </summary>
        public async Task ExportCsvToFileAsync(string filePath)
        {
            if (Results.Count == 0) return;

            try
            {
                var text = BuildCsvContent();
                await System.IO.File.WriteAllTextAsync(filePath, text);
                StatusMessage = $"CSV exported to {System.IO.Path.GetFileName(filePath)} ({Results.Count} rows)";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Export failed: {ex.Message}";
            }
        }

        [RelayCommand]
        public async Task LoadResultDetailAsync(TestRunSummary? summary)
        {
            if (summary == null) return;
            IsLoading = true;
            try
            {
                var detail = await Task.Run(() => _resultsService.LoadResult(summary.DirectoryPath));
                Results.Clear();
                if (detail?.ProcessedResults != null)
                {
                    foreach (var r in detail.ProcessedResults)
                        Results.Add(r);

                    RawResults = detail.RawResults ?? new List<RawResultData>();

                    var compTimes = detail.ProcessedResults.Select(r => r.CompTime).Where(t => t > 0).ToList();
                    AverageAllTransitions = compTimes.Any() ? $"{compTimes.Average():F2}ms" : "N/A";

                    var perTimes = detail.ProcessedResults.Select(r => r.PerTime).Where(t => t > 0).ToList();
                    AverageGtg = perTimes.Any() ? $"{perTimes.Average():F2}ms" : "N/A";

                    var overshoots = detail.ProcessedResults.Select(r => r.Overshoot).ToList();
                    AverageOvershoot = overshoots.Any(o => o != 0) ? $"{overshoots.Where(o => o != 0).Average():F1}%" : "0%";

                    var vrrs = detail.ProcessedResults.Select(r => r.VisualResponseRating).Where(v => v > 0).ToList();
                    AverageVrr = vrrs.Any() ? $"{vrrs.Average():F1}" : "N/A";

                    StatusTitle = $"{detail.DateAndTime}";
                    StatusMessage = $"{detail.MonitorName} @ {detail.RefreshRate}Hz - {detail.ProcessedResults.Count} transitions";
                }
            }
            finally
            {
                IsLoading = false;
            }
        }

        public void LoadImportedRaw(string rawPath)
        {
            var imported = _resultsService.ImportOriginalRaw(rawPath);

            ResultRuns.Clear();
            ResultRuns.Add(Path.GetFileName(Path.GetDirectoryName(rawPath)) ?? Path.GetFileName(rawPath));
            _summaries.Clear();

            Results.Clear();
            foreach (var r in imported.ProcessedResults)
                Results.Add(r);

            RawResults = imported.RawResults ?? new List<RawResultData>();

            var compTimes = imported.ProcessedResults.Select(r => r.CompTime).Where(t => t > 0).ToList();
            AverageAllTransitions = compTimes.Any() ? $"{compTimes.Average():F2}ms" : "N/A";

            var perTimes = imported.ProcessedResults.Select(r => r.PerTime).Where(t => t > 0).ToList();
            AverageGtg = perTimes.Any() ? $"{perTimes.Average():F2}ms" : "N/A";

            var overshoots = imported.ProcessedResults.Select(r => r.Overshoot).Where(o => o != 0).ToList();
            AverageOvershoot = overshoots.Any() ? $"{overshoots.Average():F1}%" : "0%";

            var vrrs = imported.ProcessedResults.Select(r => r.VisualResponseRating).Where(v => v > 0).ToList();
            AverageVrr = vrrs.Any() ? $"{vrrs.Average():F1}" : "N/A";

            StatusTitle = imported.RunName;
            StatusMessage = $"Imported results: {imported.ProcessedResults.Count} transitions";
            SelectedRun = ResultRuns.FirstOrDefault();

            ImportedRawLoaded?.Invoke(imported.RunName, imported.ProcessedResults, imported.RawResults);
            ResultsChanged?.Invoke();
        }
    }
}
