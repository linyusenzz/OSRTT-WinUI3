using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace OSRTT_WinUI3.Services
{
    /// <summary>
    /// Application settings service using JSON-based persistence.
    /// Replaces the WinForms Properties.Settings system.
    /// </summary>
    public class SettingsService
    {
        private readonly string _settingsPath;
        private AppSettings _settings;

        public AppSettings Settings => _settings;

        public SettingsService()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appFolder = Path.Combine(appData, "OSRTT-WinUI3");
            Directory.CreateDirectory(appFolder);
            _settingsPath = Path.Combine(appFolder, "settings.json");
            _settings = new AppSettings();
            Load();
        }

        public void Load()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string json = File.ReadAllText(_settingsPath);
                    _settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                }
            }
            catch
            {
                _settings = new AppSettings();
            }
        }

        public void Save()
        {
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(_settings, options);
                File.WriteAllText(_settingsPath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Settings save error: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Application settings model
    /// </summary>
    public class AppSettings
    {
        // Test settings (matches original Properties.Settings.Default)
        public int  Runs       { get; set; } = 2;    // original default testCount = 2
        public bool VSyncState { get; set; } = false; // original VSyncState default
        public bool USBOutput  { get; set; }
        public bool MinToTray  { get; set; }
        public double TimeBetween    { get; set; } = 0.3;
        public int    NumberOfClicks { get; set; } = 20;

        // Display settings
        public int SelectedMonitorIndex    { get; set; }
        public int SelectedFPSIndex        { get; set; }
        public int SelectedCaptureTimeIndex { get; set; } = 1; // default N1 = 100ms
        public int SelectedVSyncIndex      { get; set; }

        // Game window size (0=Fullscreen, 1=50%, 2=25%, 3=10%)
        public int WindowedMode { get; set; } = 0;

        // Process settings
        public string RtMethod { get; set; } = "Standard";
        public string OsMethod { get; set; } = "Standard";
        public int MovingAverageSize { get; set; } = 10;
        public bool GammaCorrected { get; set; } = true;
        public bool FlickerCulling { get; set; } = true;

        // Window state
        public double WindowWidth { get; set; } = 1200;
        public double WindowHeight { get; set; } = 800;

        // UI settings (0=System, 1=Light, 2=Dark; 0=English, 1=Chinese)
        public int ThemeIndex { get; set; } = 2;
        public int LanguageIndex { get; set; } = 0;
    }
}
