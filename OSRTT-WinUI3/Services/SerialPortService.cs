using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Management;
using System.Threading;
using System.Threading.Tasks;
using OSRTT_WinUI3.Models;

namespace OSRTT_WinUI3.Services
{
    public class SerialPortService : IDisposable
    {
        // Events
        public event EventHandler<DeviceInfo>? DeviceConnected;
        public event EventHandler? DeviceDisconnected;
        public event EventHandler<string>? RawMessageReceived;
        public event EventHandler<string>? ErrorOccurred;
        public event EventHandler<double>? FirmwareVersionReceived;
        public event EventHandler<int>? BoardTypeReceived;
        public event EventHandler<string>? SerialNumberReceived;
        public event EventHandler? HandshakeReceived;
        public event EventHandler? ReadyToTestReceived;

        private SerialPort? _port;
        private DeviceInfo? _currentDevice;
        private CancellationTokenSource? _readCts;
        private Thread? _readThread;
        private readonly object _writeLock = new();
        private bool _disposed;

        public DeviceInfo? CurrentDevice => _currentDevice;
        public bool IsConnected => _port?.IsOpen == true && _currentDevice?.IsConnected == true;

        // ── Device discovery ────────────────────────────────────────────────────
        public List<DeviceInfo> DiscoverDevices()
        {
            var devices = new List<DeviceInfo>();
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT * FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%'");
                foreach (ManagementObject obj in searcher.Get())
                {
                    string caption = obj["Caption"]?.ToString() ?? "";
                    if (caption.Contains("Adafruit", StringComparison.OrdinalIgnoreCase) ||
                        caption.Contains("ItsyBitsy", StringComparison.OrdinalIgnoreCase) ||
                        caption.Contains("Feather",   StringComparison.OrdinalIgnoreCase))
                    {
                        int start = caption.LastIndexOf("(COM");
                        if (start >= 0)
                        {
                            int end = caption.IndexOf(')', start);
                            if (end > start)
                            {
                                string port = caption.Substring(start + 1, end - start - 1);
                                bool expert = caption.Contains("Feather", StringComparison.OrdinalIgnoreCase);
                                devices.Add(new DeviceInfo
                                {
                                    PortName  = port,
                                    BoardType = expert ? 2 : 1,
                                    IsConnected = false
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { ErrorOccurred?.Invoke(this, $"Discovery error: {ex.Message}"); }

            if (devices.Count == 0)
                foreach (string p in SerialPort.GetPortNames())
                    devices.Add(new DeviceInfo { PortName = p, BoardType = -1 });

            return devices;
        }

        // ── Connect — mirrors original connectToBoard() exactly ─────────────────
        // Original: open port → start read thread → Write("I1") → Write("V"+vsync)
        // No delays, no "FW", no DiscardInBuffer.
        public async Task<bool> ConnectAsync(DeviceInfo device)
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (_port?.IsOpen == true) Disconnect();

                    _port = new SerialPort
                    {
                        PortName      = device.PortName,
                        BaudRate      = 115200,
                        DtrEnable     = true,
                        ReadTimeout   = 5000,
                        WriteTimeout  = 5000,
                        ReadBufferSize = 1048576
                        // NewLine and Encoding left at defaults — matches original
                    };
                    _port.Open();

                    if (!_port.IsOpen) return false;

                    device.IsConnected = true;
                    _currentDevice = device;

                    StartReadThread();

                    // Original sends "I" + (testCount-1) immediately — no delays, no "FW"
                    // We use runs=2 as default (sends "I1", same as original with testCount=2)
                    _port.Write("I1");
                    System.Diagnostics.Debug.WriteLine("[SERIAL TX] I1");

                    // Original sends VSync immediately after "I"
                    _port.Write("VFalse");
                    System.Diagnostics.Debug.WriteLine("[SERIAL TX] VFalse");

                    DeviceConnected?.Invoke(this, device);
                    return true;
                }
                catch (Exception ex)
                {
                    ErrorOccurred?.Invoke(this, $"Connection failed: {ex.Message}");
                    _currentDevice = null;
                    return false;
                }
            });
        }

        public void Disconnect()
        {
            try
            {
                _readCts?.Cancel();
                if (_port?.IsOpen == true)
                {
                    try { _port.Write("X"); } catch { }
                    Thread.Sleep(100);
                    _port.Close();
                }
                if (_currentDevice != null)
                {
                    _currentDevice.IsConnected = false;
                    _currentDevice = null;
                }
                DeviceDisconnected?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex) { ErrorOccurred?.Invoke(this, $"Disconnect error: {ex.Message}"); }
        }

        public bool SendCommand(string command)
        {
            lock (_writeLock)
            {
                try
                {
                    if (_port?.IsOpen == true) { _port.Write(command); return true; }
                }
                catch (Exception ex) { ErrorOccurred?.Invoke(this, $"Send error: {ex.Message}"); }
                return false;
            }
        }

        // ── Serial read thread — mirrors original Read() ─────────────────────────
        private void StartReadThread()
        {
            _readCts?.Cancel();
            _readCts = new CancellationTokenSource();
            var ct = _readCts.Token;

            _readThread = new Thread(() =>
            {
                while (!ct.IsCancellationRequested && _port?.IsOpen == true)
                {
                    try
                    {
                        string? line = _port.ReadLine();
                        if (string.IsNullOrEmpty(line)) continue;

                        // Trim like original (ReadLine with default "\n" includes "\r")
                        string msg = line.Trim();
                        System.Diagnostics.Debug.WriteLine($"[SERIAL RX] {msg}");

                        RawMessageReceived?.Invoke(this, msg);
                        ParseMessage(msg);
                    }
                    catch (TimeoutException) { }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex)
                    {
                        if (!ct.IsCancellationRequested)
                            ErrorOccurred?.Invoke(this, $"Read error: {ex.Message}");
                        break;
                    }
                }
            });
            _readThread.IsBackground = true;
            _readThread.Name = "SerialRead";
            _readThread.Start();
        }

        // ── Protocol parsing — mirrors original message handler ─────────────────
        // Original Handshake: setCaptureTime() + setFPSLimit()
        //   setCaptureTime → "N" + captureTime  (default 1 = 100ms for <140Hz)
        //   setFPSLimit    → "L" + fps.ToString("000")  (default "L049")
        // We do NOT echo "Handshake" — that would trigger 'H' (ADCHighSpeedMode) on the board.
        private void ParseMessage(string msg)
        {
            try
            {
                if (msg.StartsWith("FW", StringComparison.OrdinalIgnoreCase))
                {
                    string v = msg[2..].Trim();
                    while (v.Length > 0 && (v[0] == ':' || char.ToLower(v[0]) == 'v'))
                        v = v[1..].Trim();
                    if (double.TryParse(v, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out double ver))
                    {
                        if (_currentDevice != null) _currentDevice.FirmwareVersion = ver;
                        FirmwareVersionReceived?.Invoke(this, ver);
                    }
                }
                else if (msg.StartsWith("BoardType:", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(msg["BoardType:".Length..].Trim(), out int bt))
                    {
                        if (_currentDevice != null) _currentDevice.BoardType = bt;
                        BoardTypeReceived?.Invoke(this, bt);
                    }
                }
                else if (msg.StartsWith("UniqueID:", StringComparison.OrdinalIgnoreCase))
                {
                    string uid = msg["UniqueID:".Length..].Trim();
                    if (_currentDevice != null) _currentDevice.SerialNumber = uid;
                    SerialNumberReceived?.Invoke(this, uid);
                }
                else if (msg.Contains("Handshake", StringComparison.OrdinalIgnoreCase))
                {
                    // setCaptureTime(): send "N1" (100ms) — matches original default for <140Hz
                    // Do NOT echo "Handshake" — 'H' cmd triggers ADCHighSpeedMode on board
                    SendCommand("N1");
                    System.Diagnostics.Debug.WriteLine("[SERIAL TX] N1 (setCaptureTime)");
                    // setFPSLimit(): original sends "L" + fps_key.ToString("000"), default key=49
                    SendCommand("L049");
                    System.Diagnostics.Debug.WriteLine("[SERIAL TX] L049 (setFPSLimit)");
                    HandshakeReceived?.Invoke(this, EventArgs.Empty);
                }
                else if (msg.Contains("Ready to test", StringComparison.OrdinalIgnoreCase))
                {
                    ReadyToTestReceived?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ParseMessage error: {ex.Message}");
            }
        }

        // ── Helpers used by TestRunnerService ───────────────────────────────────
        public void SetRunCount(int runs)       => SendCommand($"M{runs - 1}");
        public void SetVsync(bool enabled)      => SendCommand($"V{enabled}");
        public void CancelTest()                => SendCommand("X");

        public void Dispose()
        {
            if (_disposed) return;
            Disconnect();
            _port?.Dispose();
            _readCts?.Dispose();
            _disposed = true;
            GC.SuppressFinalize(this);
        }
    }
}
