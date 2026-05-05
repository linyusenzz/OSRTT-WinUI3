using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OSRTT_WinUI3.Services;

namespace OSRTT_WinUI3.ViewModels
{
    public partial class SettingsViewModel : ObservableObject
    {
        private readonly SettingsService _settingsService;
        private readonly UpdateService _updateService;

        // General settings
        [ObservableProperty]
        private bool _minToTray;

        [ObservableProperty]
        private bool _usbOutput;

        [ObservableProperty]
        private int _runs = 1;

        // Process settings
        [ObservableProperty]
        private string _rtMethod = "Standard";

        [ObservableProperty]
        private string _osMethod = "Standard";

        [ObservableProperty]
        private bool _gammaCorrected;

        [ObservableProperty]
        private bool _flickerCulling = true;

        [ObservableProperty]
        private int _movingAverageSize = 10;

        // Display settings
        [ObservableProperty]
        private int _selectedMonitorIndex;

        [ObservableProperty]
        private int _selectedFpsIndex;

        [ObservableProperty]
        private int _selectedCaptureTimeIndex;

        [ObservableProperty]
        private int _selectedVSyncIndex;

        // Theme
        [ObservableProperty]
        private int _selectedThemeIndex; // 0=System, 1=Light, 2=Dark

        [ObservableProperty]
        private int _selectedLanguageIndex; // 0=English, 1=Chinese

        // Update
        [ObservableProperty]
        private string _updateStatusText = "Not checked";

        [ObservableProperty]
        private string _softwareVersion = "4.9";

        [ObservableProperty]
        private bool _isCheckingUpdates;

        [ObservableProperty]
        private bool _updateAvailable;

        [ObservableProperty]
        private string? _downloadUrl;

        // Available options
        public string[] RtMethods { get; } = new[] { "Standard", "Tangent", "Average" };
        public string[] OsMethods { get; } = new[] { "Standard", "Gamma Corrected" };
        public string[] ThemeOptions { get; } = new[] { "System Default", "Light", "Dark" };
        public string[] LanguageOptions { get; } = new[] { "English", "中文" };
        public int[] MovingAverageSizes { get; } = new[] { 3, 5, 7, 9, 10, 11 };

        // Event for theme changes
        public event Action<int>? ThemeChanged;

        public SettingsViewModel(SettingsService settingsService, UpdateService updateService)
        {
            _settingsService = settingsService;
            _updateService = updateService;
            LoadFromSettings();
        }

        /// <summary>
        /// Load current settings from SettingsService into ViewModel properties.
        /// </summary>
        private void LoadFromSettings()
        {
            var s = _settingsService.Settings;
            MinToTray = s.MinToTray;
            UsbOutput = s.USBOutput;
            Runs = s.Runs;
            RtMethod = s.RtMethod ?? "Standard";
            OsMethod = s.OsMethod ?? "Standard";
            GammaCorrected = s.GammaCorrected;
            FlickerCulling = s.FlickerCulling;
            MovingAverageSize = s.MovingAverageSize > 0 ? s.MovingAverageSize : 10;
            SelectedMonitorIndex = s.SelectedMonitorIndex;
            SelectedFpsIndex = s.SelectedFPSIndex;
            SelectedCaptureTimeIndex = s.SelectedCaptureTimeIndex;
            SelectedVSyncIndex = s.SelectedVSyncIndex;
            SelectedThemeIndex = s.ThemeIndex;
            SelectedLanguageIndex = s.LanguageIndex;
        }

        /// <summary>
        /// Save all ViewModel properties back to settings.
        /// </summary>
        [RelayCommand]
        public void SaveSettings()
        {
            var s = _settingsService.Settings;
            s.MinToTray = MinToTray;
            s.USBOutput = UsbOutput;
            s.Runs = Runs;
            s.RtMethod = RtMethod;
            s.OsMethod = OsMethod;
            s.GammaCorrected = GammaCorrected;
            s.FlickerCulling = FlickerCulling;
            s.MovingAverageSize = MovingAverageSize;
            s.SelectedMonitorIndex = SelectedMonitorIndex;
            s.SelectedFPSIndex = SelectedFpsIndex;
            s.SelectedCaptureTimeIndex = SelectedCaptureTimeIndex;
            s.SelectedVSyncIndex = SelectedVSyncIndex;
            s.ThemeIndex = SelectedThemeIndex;
            s.LanguageIndex = SelectedLanguageIndex;
            _settingsService.Save();
        }

        /// <summary>
        /// Apply the selected theme and persist the choice.
        /// </summary>
        [RelayCommand]
        public void ApplyTheme()
        {
            ThemeChanged?.Invoke(SelectedThemeIndex);
        }

        [RelayCommand]
        public async Task CheckForUpdatesAsync()
        {
            IsCheckingUpdates = true;
            UpdateStatusText = "Checking for updates...";
            try
            {
                bool available = await _updateService.CheckForUpdateAsync(SoftwareVersion);
                UpdateAvailable = available;
                if (available)
                {
                    UpdateStatusText = $"Update available: v{_updateService.LatestVersion}";
                    DownloadUrl = _updateService.DownloadUrl;
                }
                else
                {
                    UpdateStatusText = "You are up to date!";
                    DownloadUrl = null;
                }
            }
            catch (Exception ex)
            {
                UpdateStatusText = $"Check failed: {ex.Message}";
                UpdateAvailable = false;
            }
            finally
            {
                IsCheckingUpdates = false;
            }
        }
    }
}
