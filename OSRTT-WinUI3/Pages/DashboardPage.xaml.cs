using System;
using System.Collections.Generic;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using OSRTT_WinUI3.Services;
using OSRTT_WinUI3.ViewModels;

namespace OSRTT_WinUI3.Pages
{
    public sealed partial class DashboardPage : Page
    {
        public MainViewModel ViewModel { get; }
        private readonly SerialPortService _serialPort;
        private readonly DisplayService _displayService;
        private readonly SettingsService _settings;
        private readonly DispatcherQueue _dispatcher;

        // FPS options: (display label, Key code as string, L-command suffix)
        // Source: original Main.cs fpsList — Key is the ASCII value of the keyboard key
        // Command format: "L" + int.Parse(Key).ToString("000")
        private static readonly (string Label, string Key)[] _fpsOptions =
        {
            ("1000 帧/秒", "49"),   // key '1' → L049 (default)
            ("540 帧/秒",  "234"),  // Numpad 0
            ("500 帧/秒",  "225"),  // Numpad 1
            ("480 帧/秒",  "226"),  // Numpad 2
            ("360 帧/秒",  "50"),   // key '2'
            ("240 帧/秒",  "51"),   // key '3'
            ("170 帧/秒",  "52"),   // key '4'
            ("165 帧/秒",  "53"),   // key '5'
            ("144 帧/秒",  "54"),   // key '6'
            ("120 帧/秒",  "55"),   // key '7'
            ("100 帧/秒",  "56"),   // key '8'
            ("75 帧/秒",   "57"),   // key '9'
            ("60 帧/秒",   "48"),   // key '0'
        };

        private bool _suppressSettingsEvents;

        public DashboardPage()
        {
            this.InitializeComponent();
            ViewModel = App.GetService<MainViewModel>();
            _serialPort = App.GetService<SerialPortService>();
            _displayService = App.GetService<DisplayService>();
            _settings = App.GetService<SettingsService>();
            _dispatcher = DispatcherQueue.GetForCurrentThread();

            // Populate settings dropdowns
            PopulateFpsCombo();
            PopulateCaptureTimeCombo();
            PopulateVSyncCombo();
            PopulateMonitorCombo();
            PopulateGameWindowCombo();

            // Restore saved settings
            LoadSavedSettings();

            // React to device state changes
            ViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ViewModel.IsDeviceConnected) ||
                    e.PropertyName == nameof(ViewModel.DeviceStatusText) ||
                    e.PropertyName == nameof(ViewModel.BoardTypeName) ||
                    e.PropertyName == nameof(ViewModel.FirmwareVersion) ||
                    e.PropertyName == nameof(ViewModel.SerialNumber) ||
                    e.PropertyName == nameof(ViewModel.StatusMessage))
                {
                    _dispatcher.TryEnqueue(UpdateUIState);
                }
            };

            // Log raw serial messages
            _serialPort.RawMessageReceived += (_, msg) =>
            {
                _dispatcher.TryEnqueue(() => AppendLog(msg));
            };
            _serialPort.ErrorOccurred += (_, err) =>
            {
                _dispatcher.TryEnqueue(() =>
                {
                    AppendLog($"[错误] {err}");
                    DeviceStatusInfoBar.Severity = InfoBarSeverity.Error;
                    DeviceStatusInfoBar.Title = "错误";
                    DeviceStatusInfoBar.Message = err;
                });
            };

            UpdateUIState();
        }

        // ── Dropdown population ──────────────────────────────────────────────

        private void PopulateFpsCombo()
        {
            FpsCombo.Items.Clear();
            foreach (var (label, _) in _fpsOptions)
                FpsCombo.Items.Add(label);
        }

        private void PopulateCaptureTimeCombo()
        {
            CaptureTimeCombo.Items.Clear();
            CaptureTimeCombo.Items.Add("50 ms (N0)");
            CaptureTimeCombo.Items.Add("100 ms (N1)");
            CaptureTimeCombo.Items.Add("150 ms (N2)");
        }

        private void PopulateVSyncCombo()
        {
            VSyncCombo.Items.Clear();
            VSyncCombo.Items.Add("关闭");
            VSyncCombo.Items.Add("开启");
        }

        private void PopulateGameWindowCombo()
        {
            GameWindowCombo.Items.Clear();
            GameWindowCombo.Items.Add("全屏");
            GameWindowCombo.Items.Add("窗口化 50%");
            GameWindowCombo.Items.Add("窗口化 25%");
            GameWindowCombo.Items.Add("窗口化 10%");
        }

        private void PopulateMonitorCombo()
        {
            MonitorCombo.Items.Clear();
            try
            {
                var displays = _displayService.GetDisplays();
                foreach (var d in displays)
                {
                    string label = $"{d.Name}";
                    if (d.Freq > 0)
                        label += $" ({d.Freq} Hz)";
                    if (!string.IsNullOrWhiteSpace(d.Resolution) && d.Resolution != "?x?")
                        label += $" – {d.Resolution}";
                    MonitorCombo.Items.Add(label);
                }
            }
            catch
            {
                MonitorCombo.Items.Add("主显示器");
            }
        }

        private void LoadSavedSettings()
        {
            _suppressSettingsEvents = true;

            int fpsIdx = Math.Clamp(_settings.Settings.SelectedFPSIndex, 0, _fpsOptions.Length - 1);
            FpsCombo.SelectedIndex = fpsIdx;

            int capIdx = Math.Clamp(_settings.Settings.SelectedCaptureTimeIndex, 0, 2);
            CaptureTimeCombo.SelectedIndex = capIdx;

            VSyncCombo.SelectedIndex = _settings.Settings.VSyncState ? 1 : 0;

            int monIdx = Math.Clamp(_settings.Settings.SelectedMonitorIndex, 0,
                                    Math.Max(0, MonitorCombo.Items.Count - 1));
            MonitorCombo.SelectedIndex = monIdx;

            TestRunCount.Value = Math.Clamp(_settings.Settings.Runs, 1, 10);

            int winIdx = Math.Clamp(_settings.Settings.WindowedMode, 0, 3);
            GameWindowCombo.SelectedIndex = winIdx;

            _suppressSettingsEvents = false;
        }

        // ── Settings change handlers ─────────────────────────────────────────

        private void FpsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            int idx = FpsCombo.SelectedIndex;
            if (idx < 0 || idx >= _fpsOptions.Length) return;

            _settings.Settings.SelectedFPSIndex = idx;
            _settings.Save();
            UpdateOverviewPanel();

            if (_serialPort.IsConnected)
            {
                string key = _fpsOptions[idx].Key;
                string cmd = "L" + int.Parse(key).ToString("000");
                _serialPort.SendCommand(cmd);
                AppendLog($"FPS -> {_fpsOptions[idx].Label} ({cmd})");
            }
        }

        private void CaptureTimeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            int idx = CaptureTimeCombo.SelectedIndex;
            if (idx < 0) return;

            _settings.Settings.SelectedCaptureTimeIndex = idx;
            _settings.Save();
            UpdateOverviewPanel();

            if (_serialPort.IsConnected)
            {
                _serialPort.SendCommand($"N{idx}");
                AppendLog($"采集时间 -> {idx * 50 + 50}ms (N{idx})");
            }
        }

        private void VSyncCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            bool vsync = VSyncCombo.SelectedIndex == 1;
            _settings.Settings.VSyncState = vsync;
            _settings.Save();
            UpdateOverviewPanel();
        }

        private void MonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            int idx = MonitorCombo.SelectedIndex;
            if (idx >= 0)
            {
                _settings.Settings.SelectedMonitorIndex = idx;
                _settings.Save();
                UpdateOverviewPanel();
            }
        }

        private void GameWindowCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            int idx = GameWindowCombo.SelectedIndex;
            if (idx < 0) return;
            _settings.Settings.WindowedMode = idx;
            _settings.Save();
            UpdateOverviewPanel();
        }

        private void TestRunCount_ValueChanged(NumberBox _, NumberBoxValueChangedEventArgs e)
        {
            if (_suppressSettingsEvents) return;
            if (double.IsNaN(e.NewValue)) return;
            int runs = Math.Max(1, (int)e.NewValue);
            _settings.Settings.Runs = runs;
            _settings.Save();
            UpdateOverviewPanel();
        }

        // ── Connect button ───────────────────────────────────────────────────

        private async void ConnectBtn_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel.IsDeviceConnected)
            {
                ViewModel.DisconnectDeviceCommand.Execute(null);
            }
            else
            {
                ConnectBtn.IsEnabled = false;
                ConnectProgress.IsActive = true;
                ConnectProgress.Visibility = Visibility.Visible;
                DeviceStatusInfoBar.Severity = InfoBarSeverity.Informational;
                DeviceStatusInfoBar.Title = "正在连接";
                DeviceStatusInfoBar.Message = "正在搜索 OSRTT 设备...";
                AppendLog("正在搜索设备...");

                await ViewModel.ConnectDeviceCommand.ExecuteAsync(null);

                ConnectProgress.IsActive = false;
                ConnectProgress.Visibility = Visibility.Collapsed;

                // After connecting, push current FPS setting to board
                if (_serialPort.IsConnected && FpsCombo.SelectedIndex >= 0)
                {
                    int idx = FpsCombo.SelectedIndex;
                    if (idx < _fpsOptions.Length)
                    {
                        string key = _fpsOptions[idx].Key;
                        string cmd = "L" + int.Parse(key).ToString("000");
                        _serialPort.SendCommand(cmd);
                    }
                }

                UpdateUIState();
            }
        }

        // ── UI state management ──────────────────────────────────────────────

        private void UpdateUIState()
        {
            bool connected = ViewModel.IsDeviceConnected;

            ConnectBtn.IsEnabled = true;
            ConnectBtn.Content = connected ? "断开连接" : "连接设备";

            BtnResponseTime.IsEnabled = true;
            BtnGamma.IsEnabled = true;
            BtnInputLag.IsEnabled = true;

            ResponseTimeStateText.Text = connected ? "已连接" : "未连接";
            GammaStateText.Text = connected ? "已连接" : "未连接";
            InputLagStateText.Text = connected ? "已连接" : "未连接";

            DeviceInfoExpander.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;

            if (connected)
            {
                DeviceStatusInfoBar.Severity = InfoBarSeverity.Success;
                DeviceStatusInfoBar.Title = "设备已连接";
                DeviceStatusInfoBar.Message = $"{ViewModel.BoardTypeName}，{ViewModel.StatusMessage}";

                BoardTypeText.Text = ViewModel.BoardTypeName;
                FirmwareText.Text = ViewModel.FirmwareVersion;
                SerialText.Text = ViewModel.SerialNumber;
                PortText.Text = ViewModel.StatusMessage;

                AppendLog($"已连接：{ViewModel.BoardTypeName} | 固件 {ViewModel.FirmwareVersion}");
            }
            else
            {
                DeviceStatusInfoBar.Severity = InfoBarSeverity.Informational;
                DeviceStatusInfoBar.Title = "设备状态";
                DeviceStatusInfoBar.Message = ViewModel.StatusMessage ?? "未连接设备";

                BoardTypeText.Text = "--";
                FirmwareText.Text = "--";
                SerialText.Text = "--";
                PortText.Text = "--";
            }

            UpdateOverviewPanel();
        }

        private void UpdateOverviewPanel()
        {
            if (OverviewConnectionText is null) return;

            bool connected = ViewModel.IsDeviceConnected;
            OverviewConnectionText.Text = connected ? "已连接" : "未连接";
            OverviewBoardTypeText.Text = connected && !string.IsNullOrWhiteSpace(ViewModel.BoardTypeName)
                ? ViewModel.BoardTypeName
                : "--";
            OverviewFirmwareText.Text = connected ? ViewModel.FirmwareVersion : "--";
            OverviewSerialText.Text = connected && !string.IsNullOrWhiteSpace(ViewModel.SerialNumber)
                ? ViewModel.SerialNumber
                : "等待连接";
            OverviewStatusText.Text = string.IsNullOrWhiteSpace(ViewModel.StatusMessage)
                ? "等待连接 OSRTT 设备"
                : ViewModel.StatusMessage;

            OverviewMonitorText.Text = SelectedItemText(MonitorCombo);
            OverviewFpsText.Text = SelectedItemText(FpsCombo);
            OverviewCaptureText.Text = SelectedItemText(CaptureTimeCombo);
            OverviewVSyncText.Text = SelectedItemText(VSyncCombo);

            int runs = double.IsNaN(TestRunCount.Value) ? _settings.Settings.Runs : (int)TestRunCount.Value;
            OverviewRunsText.Text = $"{Math.Clamp(runs, 1, 10)}";
            OverviewWindowText.Text = SelectedItemText(GameWindowCombo);
        }

        private static string SelectedItemText(ComboBox combo)
        {
            return combo.SelectedItem?.ToString() ?? "--";
        }

        // ── Log ──────────────────────────────────────────────────────────────

        private void AppendLog(string message)
        {
            var paragraph = LogOutput.Blocks.Count > 0
                ? LogOutput.Blocks[0] as Paragraph
                : new Paragraph();

            if (paragraph != null)
            {
                paragraph.Inlines.Add(new Run { Text = $"\n{message}" });

                if (paragraph.Inlines.Count > 500)
                    paragraph.Inlines.RemoveAt(0);
            }
        }

        // ── Navigation ───────────────────────────────────────────────────────

        private void GoToResponseTime(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.IsDeviceConnected)
            {
                DeviceStatusInfoBar.Severity = InfoBarSeverity.Informational;
                DeviceStatusInfoBar.Title = "请先连接设备";
                DeviceStatusInfoBar.Message = "连接后才能进入响应时间测试";
                AppendLog("请先连接设备后再进入响应时间测试。");
                return;
            }

            if (Parent is Frame frame)
                frame.Navigate(typeof(ResponseTimePage));
        }

        private void GoToGamma(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.IsDeviceConnected)
            {
                DeviceStatusInfoBar.Severity = InfoBarSeverity.Informational;
                DeviceStatusInfoBar.Title = "请先连接设备";
                DeviceStatusInfoBar.Message = "连接后才能进入 Gamma 校准";
                AppendLog("请先连接设备后再进入 Gamma 校准。");
                return;
            }

            if (Parent is Frame frame)
                frame.Navigate(typeof(GammaPage));
        }

        private void GoToInputLag(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.IsDeviceConnected)
            {
                DeviceStatusInfoBar.Severity = InfoBarSeverity.Informational;
                DeviceStatusInfoBar.Title = "请先连接设备";
                DeviceStatusInfoBar.Message = "连接后才能进入输入延迟测试";
                AppendLog("请先连接设备后再进入输入延迟测试。");
                return;
            }

            if (Parent is Frame frame)
                frame.Navigate(typeof(InputLagPage));
        }

        private void GoToResults(object sender, RoutedEventArgs e)
        {
            if (Parent is Frame frame)
                frame.Navigate(typeof(ResultsPage));
        }

        private void GoToHeatmaps(object sender, RoutedEventArgs e)
        {
            if (Parent is Frame frame)
                frame.Navigate(typeof(HeatmapsPage));
        }
    }
}
