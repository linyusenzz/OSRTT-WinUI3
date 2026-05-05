using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OSRTT_WinUI3.Models;
using OSRTT_WinUI3.Services;
using OSRTT_WinUI3.ViewModels;

namespace OSRTT_WinUI3.Pages
{
    public sealed partial class ResponseTimePage : Page
    {
        private readonly SerialPortService _serialPort;
        private readonly TestRunnerService _testRunner;
        private readonly SettingsService   _settings;
        private readonly DispatcherQueue   _dispatcher;
        private bool _isTestRunning;
        private bool _suppressSettingsEvents = true;

        public ResponseTimePage()
        {
            this.InitializeComponent();
            _serialPort = App.GetService<SerialPortService>();
            _testRunner  = App.GetService<TestRunnerService>();
            _settings    = App.GetService<SettingsService>();
            _dispatcher  = DispatcherQueue.GetForCurrentThread();

            // Restore persisted settings into controls
            _suppressSettingsEvents = true;
            RunsBox.Value          = Math.Clamp(_settings.Settings.Runs, 1, 10);
            VSyncToggle.IsOn       = _settings.Settings.VSyncState;
            CaptureTimeBox.SelectedIndex = Math.Clamp(_settings.Settings.SelectedCaptureTimeIndex, 0, 2);
            _suppressSettingsEvents = false;

            _serialPort.DeviceConnected    += (_, _) => _dispatcher.TryEnqueue(UpdateButtonStates);
            _serialPort.DeviceDisconnected += (_, _) => _dispatcher.TryEnqueue(() =>
            {
                if (_isTestRunning) SetTestRunning(false);
                UpdateButtonStates();
            });
            _serialPort.ErrorOccurred += (_, err) => _dispatcher.TryEnqueue(() =>
            {
                StatusInfoBar.Severity = InfoBarSeverity.Error;
                StatusInfoBar.Title    = "Error";
                StatusInfoBar.Message  = err;
                if (_isTestRunning) SetTestRunning(false);
            });

            UpdateButtonStates();
        }

        // ── Settings controls ────────────────────────────────────────────────
        private void RunsBox_ValueChanged(NumberBox _, NumberBoxValueChangedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            if (double.IsNaN(e.NewValue)) return;
            int runs = Math.Clamp((int)e.NewValue, 1, 10);
            _settings.Settings.Runs = runs;
            _settings.Save();
        }

        private void VSyncToggle_Toggled(object _, RoutedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            _settings.Settings.VSyncState = VSyncToggle.IsOn;
            _settings.Save();
        }

        private void CaptureTimeBox_SelectionChanged(object _, SelectionChangedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            if (CaptureTimeBox.SelectedIndex < 0) return;
            _settings.Settings.SelectedCaptureTimeIndex = CaptureTimeBox.SelectedIndex;
            _settings.Save();

            // Send capture time to board immediately if connected (N0/N1/N2)
            if (_serialPort.IsConnected)
                _serialPort.SendCommand($"N{CaptureTimeBox.SelectedIndex}");
        }

        // ── Button states ────────────────────────────────────────────────────
        private void UpdateButtonStates()
        {
            bool connected = _serialPort.IsConnected;

            if (_isTestRunning)
            {
                StartBtn.IsEnabled = false;
                StopBtn.IsEnabled  = true;
                StartBtn.Content   = "Running...";
            }
            else
            {
                StartBtn.IsEnabled = connected;
                StopBtn.IsEnabled  = false;
                StartBtn.Content   = "Start Response Time Test";
            }

            if (!connected && !_isTestRunning)
            {
                StatusInfoBar.Severity = InfoBarSeverity.Warning;
                StatusInfoBar.Title    = "Not Connected";
                StatusInfoBar.Message  = "Connect a device before starting a test";
            }
        }

        // ── Test control ─────────────────────────────────────────────────────
        private async void StartBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!_serialPort.IsConnected) return;

            int  runs  = Math.Max(1, (int)RunsBox.Value);
            bool vsync = VSyncToggle.IsOn;

            SetTestRunning(true);
            StatusInfoBar.Severity = InfoBarSeverity.Informational;
            StatusInfoBar.Title    = "Test Running";
            StatusInfoBar.Message  = "Sending settings to device...";

            _testRunner.StatusChanged    += OnTestStatusChanged;
            _testRunner.ProgressChanged  += OnTestProgress;
            _testRunner.ErrorOccurred    += OnTestError;
            _testRunner.TestCompleted    += OnTestCompleted;
            _testRunner.TestCancelled    += OnTestCancelled;

            await _testRunner.StartResponseTimeTestAsync(runs, vsync);
        }

        private void StopBtn_Click(object sender, RoutedEventArgs e)
        {
            _testRunner.CancelTest();
            UnsubscribeTestEvents();
            SetTestRunning(false);
            StatusInfoBar.Severity = InfoBarSeverity.Warning;
            StatusInfoBar.Title    = "Cancelled";
            StatusInfoBar.Message  = "Test was cancelled";
        }

        // ── Event handlers ───────────────────────────────────────────────────
        private void OnTestStatusChanged(object? sender, string status)
        {
            _dispatcher.TryEnqueue(() =>
            {
                StatusInfoBar.Severity = InfoBarSeverity.Informational;
                StatusInfoBar.Title    = "Test Running";
                StatusInfoBar.Message  = status;
            });
        }

        private void OnTestProgress(object? sender, int pct)
        {
            _dispatcher.TryEnqueue(() =>
            {
                TestProgress.Value = pct;
                RunLabel.Text      = $"{pct}%";
            });
        }

        private void OnTestError(object? sender, string error)
        {
            _dispatcher.TryEnqueue(() =>
            {
                StatusInfoBar.Severity = InfoBarSeverity.Error;
                StatusInfoBar.Title    = "Error";
                StatusInfoBar.Message  = error;
                UnsubscribeTestEvents();
                SetTestRunning(false);
            });
        }

        private void OnTestCompleted(object? sender, List<ProcessedResult> results)
        {
            _dispatcher.TryEnqueue(() =>
            {
                results ??= new List<ProcessedResult>();
                string label = $"Test {DateTime.Now:yyyy-MM-dd HH:mm:ss}";

                // Push to shared ViewModels (both are singletons)
                var rawResults = App.GetService<TestRunnerService>().LastResult?.RawResults;
                App.GetService<ResultsViewModel>().LoadDirectResults(results, label, rawResults);
                App.GetService<HeatmapViewModel>().SetData(results);

                // Show summary stats
                double avgAll = AveragePositive(results, r => r.CompTime);
                double avgInit = AveragePositive(results, r => r.InitTime);
                double avgOs = AveragePositive(results, r => r.Overshoot);
                double avgVrr = AveragePositive(results, r => r.VisualResponseRating);

                AvgAllText.Text = avgAll > 0 ? $"{avgAll:F1}ms" : "--";
                AvgGtgText.Text = avgInit > 0 ? $"{avgInit:F1}ms" : "--";
                AvgOsText.Text  = avgOs > 0   ? $"{avgOs:F1}%"   : "--";
                VrrText.Text    = avgVrr > 0  ? $"{avgVrr:F1}"   : "--";

                // Populate transition list
                PopulateTransitionList(results);

                TestProgress.Value     = 100;
                RunLabel.Text          = "Complete";
                StatusInfoBar.Severity = InfoBarSeverity.Success;
                StatusInfoBar.Title    = "Test Complete";
                StatusInfoBar.Message  = $"{results.Count} transitions — see Results and Heatmaps pages.";

                UnsubscribeTestEvents();
                SetTestRunning(false);
            });
        }

        private void OnTestCancelled(object? sender, EventArgs e)
        {
            _dispatcher.TryEnqueue(() => { UnsubscribeTestEvents(); SetTestRunning(false); });
        }

        private void UnsubscribeTestEvents()
        {
            _testRunner.StatusChanged   -= OnTestStatusChanged;
            _testRunner.ProgressChanged -= OnTestProgress;
            _testRunner.ErrorOccurred   -= OnTestError;
            _testRunner.TestCompleted   -= OnTestCompleted;
            _testRunner.TestCancelled   -= OnTestCancelled;
        }

        private void SetTestRunning(bool running)
        {
            _isTestRunning = running;
            UpdateButtonStates();
            if (running)
            {
                TestProgress.Value = 0;
                RunLabel.Text      = "Running...";
                AvgAllText.Text    = "-- ms";
                AvgGtgText.Text    = "-- ms";
                AvgOsText.Text     = "-- %";
                VrrText.Text       = "--";
                TransitionList.Items.Clear();
            }
        }

        // ── Transition list ──────────────────────────────────────────────────
        private void PopulateTransitionList(List<ProcessedResult> results)
        {
            TransitionList.Items.Clear();
            if (results == null) return;
            foreach (var r in results)
            {
                string arrow = r.StartingRGB < r.EndRGB ? "↑" : "↓";
                TransitionList.Items.Add(
                    $"{r.StartingRGB,3} → {r.EndRGB,3}  {arrow}  " +
                    $"IRT: {r.InitTime:F1}ms  PRT: {r.PerTime:F1}ms  CRT: {r.CompTime:F1}ms  " +
                    $"OS: {r.Overshoot:F1}%  Visual Response Rating: {r.VisualResponseRating:F0}");
            }
        }

        private static double AveragePositive(IEnumerable<ProcessedResult> results, Func<ProcessedResult, double> selector)
        {
            var values = results.Select(selector).Where(v => v > 0).ToList();
            return values.Count > 0 ? values.Average() : 0;
        }
    }
}
