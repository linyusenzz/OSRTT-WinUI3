using System;
using System.Collections.Generic;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OSRTT_WinUI3.Services;

namespace OSRTT_WinUI3.ViewModels
{
    public partial class LiveViewViewModel : ObservableObject
    {
        private readonly SerialPortService _serialPort;
        private readonly List<double> _lightValues = new();
        private readonly List<double> _timeValues = new();
        private readonly Stopwatch _stopwatch = new();
        private int _sampleCount;
        private DateTime _lastRateCalc = DateTime.UtcNow;
        private int _lastRateCount;

        [ObservableProperty]
        private bool _isLiveViewActive;

        [ObservableProperty]
        private string _statusText = "Ready";

        [ObservableProperty]
        private double _currentLightLevel;

        [ObservableProperty]
        private int _currentRgbValue;

        [ObservableProperty]
        private double _samplesPerSecond;

        [ObservableProperty]
        private double _duration;

        [ObservableProperty]
        private bool _isDeviceConnected;

        // Event for chart updates
        public event Action? ChartDataUpdated;

        // Chart data access
        public IReadOnlyList<double> LightValues => _lightValues;
        public IReadOnlyList<double> TimeValues => _timeValues;

        // Maximum samples to keep in the rolling window
        public int MaxSamples { get; set; } = 2000;

        public LiveViewViewModel(SerialPortService serialPort)
        {
            _serialPort = serialPort;
            _serialPort.DeviceConnected += (_, _) => IsDeviceConnected = true;
            _serialPort.DeviceDisconnected += (_, _) =>
            {
                IsDeviceConnected = false;
                if (IsLiveViewActive) StopLiveView();
            };
            _serialPort.RawMessageReceived += OnRawMessageReceived;
        }

        [RelayCommand]
        public void StartLiveView()
        {
            if (!_serialPort.IsConnected) return;

            _lightValues.Clear();
            _timeValues.Clear();
            _sampleCount = 0;
            _lastRateCount = 0;
            _lastRateCalc = DateTime.UtcNow;

            _serialPort.SendCommand("L");
            _stopwatch.Restart();

            IsLiveViewActive = true;
            StatusText = "Live view active - receiving data";
        }

        [RelayCommand]
        public void StopLiveView()
        {
            _serialPort.SendCommand("X");
            _stopwatch.Stop();

            IsLiveViewActive = false;
            StatusText = $"Stopped - {_sampleCount} samples captured";
        }

        private void OnRawMessageReceived(object? sender, string message)
        {
            if (!IsLiveViewActive) return;

            // Live view data comes as a single integer (light level)
            if (int.TryParse(message.Trim(), out int lightLevel))
            {
                _sampleCount++;
                double elapsed = _stopwatch.Elapsed.TotalSeconds;

                _lightValues.Add(lightLevel);
                _timeValues.Add(elapsed);

                // Trim to rolling window
                if (_lightValues.Count > MaxSamples)
                {
                    _lightValues.RemoveAt(0);
                    _timeValues.RemoveAt(0);
                }

                CurrentLightLevel = lightLevel;
                CurrentRgbValue = LightToRgb(lightLevel);
                Duration = Math.Round(elapsed, 1);

                // Calculate samples/sec every second
                var now = DateTime.UtcNow;
                if ((now - _lastRateCalc).TotalSeconds >= 1.0)
                {
                    SamplesPerSecond = _sampleCount - _lastRateCount;
                    _lastRateCount = _sampleCount;
                    _lastRateCalc = now;
                }

                ChartDataUpdated?.Invoke();
            }
        }

        private static int LightToRgb(double lightLevel)
        {
            // Approximate reverse-gamma mapping: light level -> RGB
            // This is a rough estimate; real gamma table is in ProcessDataService
            double normalised = Math.Clamp(lightLevel / 65535.0, 0, 1);
            return (int)Math.Round(Math.Pow(normalised, 1.0 / 2.2) * 255);
        }
    }
}
