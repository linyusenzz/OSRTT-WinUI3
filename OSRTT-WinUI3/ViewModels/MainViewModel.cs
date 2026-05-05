using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OSRTT_WinUI3.Models;
using OSRTT_WinUI3.Services;

namespace OSRTT_WinUI3.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        private readonly SerialPortService _serialPort;
        private readonly UpdateService _updateService;
        private readonly SettingsService _settingsService;
        private readonly DisplayService _displayService;

        [ObservableProperty]
        private bool _isDeviceConnected;

        [ObservableProperty]
        private string _deviceStatusText = "Not Connected";

        [ObservableProperty]
        private string _firmwareVersion = "N/A";

        [ObservableProperty]
        private string _serialNumber = "N/A";

        [ObservableProperty]
        private string _boardTypeName = "";

        [ObservableProperty]
        private bool _isUpdateAvailable;

        [ObservableProperty]
        private string _softwareVersion = "4.9";

        [ObservableProperty]
        private string _statusMessage = "";

        public MainViewModel(
            SerialPortService serialPort,
            UpdateService updateService,
            SettingsService settingsService,
            DisplayService displayService)
        {
            _serialPort = serialPort;
            _updateService = updateService;
            _settingsService = settingsService;
            _displayService = displayService;
            _serialPort.DeviceConnected += OnDeviceConnected;
            _serialPort.DeviceDisconnected += OnDeviceDisconnected;
            _serialPort.ErrorOccurred += OnErrorOccurred;
            _settingsService.Load();
        }

        private void OnDeviceConnected(object? sender, DeviceInfo device)
        {
            IsDeviceConnected = true;
            DeviceStatusText = "Device Connected";
            FirmwareVersion = $"V{device.FirmwareVersion}";
            SerialNumber = device.SerialNumber;
            BoardTypeName = device.BoardTypeName;
            StatusMessage = $"Connected to {device.PortName}";
        }

        private void OnDeviceDisconnected(object? sender, System.EventArgs e)
        {
            IsDeviceConnected = false;
            DeviceStatusText = "Not Connected";
            FirmwareVersion = "N/A";
            SerialNumber = "N/A";
            BoardTypeName = "";
            StatusMessage = "Device disconnected";
        }

        private void OnErrorOccurred(object? sender, string error)
        {
            StatusMessage = error;
        }

        [RelayCommand]
        public async Task CheckForUpdatesAsync()
        {
            try
            {
                bool available = await _updateService.CheckForUpdateAsync(SoftwareVersion);
                IsUpdateAvailable = available;
                if (available) StatusMessage = $"Update available: {_updateService.LatestVersion}";
            }
            catch { }
        }

        [RelayCommand]
        public async Task ConnectDeviceAsync()
        {
            StatusMessage = "Searching for devices...";
            var devices = _serialPort.DiscoverDevices();
            if (devices.Count > 0)
            {
                bool connected = await _serialPort.ConnectAsync(devices[0]);
                if (!connected) StatusMessage = "Failed to connect to device";
            }
            else StatusMessage = "No OSRTT devices found";
        }

        [RelayCommand]
        public void DisconnectDevice()
        {
            _serialPort.Disconnect();
            StatusMessage = "Disconnected";
        }
    }
}
