using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSRTT_WinUI3.Models;

namespace OSRTT_WinUI3.Services
{
    /// <summary>
    /// Manages the response-time test flow.
    /// Mirrors original launchGameAndWaitForExit() + runTest() as closely as possible.
    /// </summary>
    public class TestRunnerService : IDisposable
    {
        private readonly SerialPortService _serialPort;
        private readonly ResultsService _resultsService;
        private readonly ProcessDataService _processData;
        private readonly SettingsService _settingsService;
        private readonly DisplayService _displayService;

        public event EventHandler<string>?             StatusChanged;
        public event EventHandler<int>?                ProgressChanged;
        public event EventHandler<List<ProcessedResult>>? TestCompleted;
        public event EventHandler<string>?             ErrorOccurred;
        public event EventHandler?                     TestCancelled;

        // ── Shared volatile state (set by serial read thread, read by test thread) ──
        private volatile bool _testStarted;      // board sent "Test Started"
        private volatile bool _gammaTest;         // true while gamma calibration running
        private volatile bool _triggerNextResult; // board sent "NEXT" after a measurement
        private volatile bool _testMode;          // board sent "Ready to test"
        private int _currentStart;
        private int _currentEnd;

        // ── Per-test state ──────────────────────────────────────────────────────
        private bool _testRunning;
        private CancellationTokenSource? _cts;
        private Thread? _runTestThread;
        private Process? _gameProcess;
        private int _totalRuns = 2;

        // ── Data (matches original results / singleResults / gamma) ─────────────
        private readonly List<List<RawResultData>> _results    = new();
        private readonly List<RawResultData>       _singleResults = new();
        private readonly List<List<RawResultData>> _allRunResults = new();
        private readonly List<GammaResult>         _gammaData  = new();
        private readonly List<int[]>               _gammaRawData = new();
        private readonly List<int>                 _testLatency = new();

        // Gray levels — updated from board "RGB Array" message
        private readonly List<int> _rgbLevels = new() { 0, 51, 102, 153, 204, 255 };

        public bool IsTestRunning => _testRunning;
        public string GameExePath { get; set; } = "";

        /// <summary>
        /// Set just before TestCompleted fires; contains both processed and raw results.
        /// Callers can read this in the TestCompleted handler.
        /// </summary>
        public TestRunResult? LastResult { get; private set; }

        public TestRunnerService(SerialPortService serialPort,
                                 ResultsService resultsService,
                                 ProcessDataService processData,
                                 SettingsService settingsService,
                                 DisplayService displayService)
        {
            _serialPort     = serialPort;
            _resultsService = resultsService;
            _processData    = processData;
            _settingsService = settingsService;
            _displayService = displayService;
            _serialPort.RawMessageReceived += OnRawMessage;
        }

        // ══════════════════════════════════════════════════════════════════════
        //  Public entry point — mirrors launchGameAndWaitForExit()
        // ══════════════════════════════════════════════════════════════════════
        public async Task StartResponseTimeTestAsync(int runCount = 2, bool vsync = false)
        {
            if (_testRunning) { ErrorOccurred?.Invoke(this, "Test already running"); return; }
            if (!_serialPort.IsConnected) { ErrorOccurred?.Invoke(this, "Device not connected"); return; }

            _cts = new CancellationTokenSource();
            _testRunning = true;
            _totalRuns   = runCount;

            _results.Clear();
            _allRunResults.Clear();
            _gammaData.Clear();
            _gammaRawData.Clear();
            _testLatency.Clear();
            _singleResults.Clear();

            try
            {
                // ── Pre-test settings (original: setFPSLimit → setRepeats → VSync) ──
                // setFPSLimit  → "L" + selected key  (already sent via Handshake; resend for safety)
                // setRepeats   → "M" + (runs-1)
                // VSync        → "V" + bool
                StatusChanged?.Invoke(this, "Sending settings...");
                int fpsKey = GetSelectedFpsKey();
                _serialPort.SendCommand("L" + fpsKey.ToString("000"));
                await Task.Delay(200, _cts.Token);
                _serialPort.SetRunCount(runCount);          // "M{n-1}"
                await Task.Delay(200, _cts.Token);
                _serialPort.SetVsync(vsync);                // "V{True/False}"
                await Task.Delay(200, _cts.Token);

                // ── Launch UE4 game ─────────────────────────────────────────────
                StatusChanged?.Invoke(this, "Launching test game...");
                string ue4 = FindGameExe();
                if (!File.Exists(ue4))
                {
                    ErrorOccurred?.Invoke(this, $"Game not found: {ue4}");
                    _testRunning = false;
                    return;
                }
                string gameArgs = BuildGameArgs();
                _gameProcess = Process.Start(new ProcessStartInfo
                {
                    FileName = ue4,
                    Arguments = gameArgs,
                    UseShellExecute = true
                });
                System.Diagnostics.Debug.WriteLine($"[TEST] Game launched: {ue4} {gameArgs}");

                // Wait for game process (original: while p.Length==0 loop)
                StatusChanged?.Invoke(this, "Waiting for game...");
                await Task.Run(() =>
                {
                    while (Process.GetProcessesByName("ResponseTimeTest-Win64-Shipping").Length == 0
                           && !_cts.Token.IsCancellationRequested)
                        Thread.Sleep(100);
                }, _cts.Token);
                if (_cts.Token.IsCancellationRequested) return;

                // ── Reset state, pre-allocate results lists ─────────────────────
                _testStarted = false;
                _testMode    = false;
                _gammaTest   = true;
                for (int r = 0; r < runCount; r++)
                    _results.Add(new List<RawResultData>());

                // ── Send "T" loop (original: while(!testMode){Sleep(200);Write("T")}) ─
                StatusChanged?.Invoke(this, "Entering test mode...");
                _serialPort.SendCommand("T");
                while (!_testMode && !_cts.Token.IsCancellationRequested)
                {
                    await Task.Delay(200, _cts.Token);
                    if (!_testMode) _serialPort.SendCommand("T");
                }
                if (_cts.Token.IsCancellationRequested) return;
                await Task.Delay(200, _cts.Token);

                await PrepareGameWindowAsync(_gameProcess, vsync, _cts.Token);

                // ── Start runTest equivalent in a background thread ─────────────
                // Original: runTestThread = new Thread(runTest); runTestThread.Start()
                //           then p[0].WaitForExit() on main thread
                StatusChanged?.Invoke(this, "Press button on board to start.");
                _testRunning = true;

                var testDone = new TaskCompletionSource<bool>();
                _runTestThread = new Thread(() =>
                {
                    try { RunTest(); }
                    finally { testDone.TrySetResult(true); }
                });
                _runTestThread.IsBackground = true;
                _runTestThread.Name = "RunTest";
                _runTestThread.Start();

                // ── Wait for game to exit (original: p[0].WaitForExit()) ─────────
                // Also watch for test completion so we can kill the game
                await Task.Run(() =>
                {
                    while (_testRunning && !_cts.Token.IsCancellationRequested)
                        Thread.Sleep(200);
                    // Test finished — kill game (matches checkWindowThread kill)
                    KillGame();
                    try { _gameProcess?.WaitForExit(3000); } catch { }
                }, _cts.Token);

                // ── Wait for RunTest thread to finish ───────────────────────────
                await testDone.Task.WaitAsync(_cts.Token).ConfigureAwait(false);

                _serialPort.CancelTest(); // final "X"

                // ── Process, save, and surface results ──────────────────────────
                StatusChanged?.Invoke(this, "Processing results...");
                bool hasData = (_allRunResults.Count > 0 && _allRunResults.Exists(r => r.Count > 0))
                            || (_results.Count > 0  && _results.Exists(r => r.Count > 0));
                if (hasData)
                {
                    var processed = ProcessResults();
                    if (processed.Count > 0)
                    {
                        var rawResults = GetAllRawResults();
                        if (_processData.CheckForABL(new List<List<RawResultData>> { rawResults }, new List<List<ProcessedResult>> { processed }))
                        {
                            ErrorOccurred?.Invoke(this,
                                "Possible ABL detected: high-brightness Complete RT values may be inflated. Use a smaller Game Window mode and rerun the test.");
                        }

                        // Save to disk so ResultsPage can load them
                        try
                        {
                            var runResult = new TestRunResult
                            {
                                RunName          = "RT-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"),
                                DateAndTime      = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                                MonitorName      = _serialPort.CurrentDevice?.SerialNumber ?? "OSRTT",
                                RefreshRate      = GetSelectedRefreshRate(),
                                FPSLimit         = fpsKey,
                                VSync            = vsync,
                                TestLatency      = new List<int>(_testLatency),
                                GammaRawData     = _gammaRawData.Select(g => g.ToArray()).ToList(),
                                ProcessedResults = processed,
                                RawResults       = rawResults
                            };
                            _resultsService.SaveResult(runResult);
                            LastResult = runResult;
                            System.Diagnostics.Debug.WriteLine("[TEST] Results saved to disk");
                        }
                        catch (Exception saveEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"[TEST] Save failed: {saveEx.Message}");
                            LastResult = new TestRunResult
                            {
                                TestLatency      = new List<int>(_testLatency),
                                GammaRawData     = _gammaRawData.Select(g => g.ToArray()).ToList(),
                                ProcessedResults = processed,
                                RawResults       = rawResults
                            };
                        }

                        TestCompleted?.Invoke(this, processed);
                    }
                    else
                    {
                        ErrorOccurred?.Invoke(this, "Processing failed — check raw data.");
                    }
                }
                else
                {
                    StatusChanged?.Invoke(this, "No data collected.");
                }
            }
            catch (OperationCanceledException)
            {
                StatusChanged?.Invoke(this, "Test cancelled.");
                TestCancelled?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke(this, $"Test error: {ex.Message}");
            }
            finally
            {
                _testRunning = false;
                KillGame();
                _gameProcess?.Dispose();
                _gameProcess = null;
            }
        }

        // ══════════════════════════════════════════════════════════════════════
        //  RunTest — exact port of original runTest() thread method
        // ══════════════════════════════════════════════════════════════════════
        private void RunTest()
        {
            int testWaitTime = _serialPort.CurrentDevice?.BoardType == 2 ? 30000 : 10000;

            // Original: while (!testStarted) Thread.Sleep(100)
            // Added CTS check so cancel button works even before button press
            while (!_testStarted)
            {
                if (_cts?.IsCancellationRequested == true) return;
                Thread.Sleep(100);
            }
            _testStarted = false;
            Thread.Sleep(100);

            // Original: while (gammaTest) Thread.Sleep(100)
            // Added: timeout + CTS check so gamma never deadlocks the thread
            StatusChanged?.Invoke(this, "Running gamma calibration...");
            var gammaSw = System.Diagnostics.Stopwatch.StartNew();
            while (_gammaTest)
            {
                if (_cts?.IsCancellationRequested == true)
                {
                    _gammaTest = false;
                    System.Diagnostics.Debug.WriteLine("[TEST] Gamma cancelled via CTS");
                    return;
                }
                if (gammaSw.ElapsedMilliseconds > 60_000) // 60-second hard timeout
                {
                    _gammaTest = false;
                    StatusChanged?.Invoke(this, "Warning: gamma timed out, continuing...");
                    System.Diagnostics.Debug.WriteLine("[TEST] Gamma timed out — forcing continue");
                    break;
                }
                Thread.Sleep(100);
            }
            System.Diagnostics.Debug.WriteLine("[TEST] Gamma complete");

            // Original: while (!testRunning) Thread.Sleep(10)
            while (!_testRunning) Thread.Sleep(10);

            // Original: while (testRunning) { ... }
            int currentRun = 0;
            while (_testRunning)
            {
                currentRun = 0;
                _currentStart = 0;
                _currentEnd   = 0;

                StatusChanged?.Invoke(this, "Running response time test...");

                for (int r = 0; r < _totalRuns; r++)
                {
                    _singleResults.Clear();

                    for (int i = 0; i < _rgbLevels.Count; i++)
                    {
                        for (int k = i + 1; k < _rgbLevels.Count; k++)
                        {
                            if (!_testRunning) break;

                            Thread.Sleep(10);

                            // Forward: i → k
                            _serialPort.SendCommand(i.ToString() + k.ToString());
                            System.Diagnostics.Debug.WriteLine($"[TEST] TX {i}{k}");

                            var sw = Stopwatch.StartNew();
                            while (sw.ElapsedMilliseconds < testWaitTime)
                            {
                                if (_currentStart == _rgbLevels[i] &&
                                    _currentEnd   == _rgbLevels[k] &&
                                    _triggerNextResult) break;
                                Thread.Sleep(10);
                            }
                            if (sw.ElapsedMilliseconds >= testWaitTime)
                            {
                                System.Diagnostics.Debug.WriteLine($"[TEST] Timeout {i}→{k}, retry");
                                _serialPort.SendCommand(i.ToString() + k.ToString());
                                sw.Restart();
                                while (sw.ElapsedMilliseconds < testWaitTime)
                                {
                                    if (_currentStart == _rgbLevels[i] &&
                                        _currentEnd   == _rgbLevels[k] &&
                                        _triggerNextResult) break;
                                    Thread.Sleep(10);
                                }
                            }
                            _triggerNextResult = false;
                            Thread.Sleep(100);

                            // Reverse: k → i
                            _serialPort.SendCommand(k.ToString() + i.ToString());
                            System.Diagnostics.Debug.WriteLine($"[TEST] TX {k}{i}");

                            sw.Restart();
                            while (sw.ElapsedMilliseconds < testWaitTime)
                            {
                                if (_currentStart == _rgbLevels[k] &&
                                    _currentEnd   == _rgbLevels[i] &&
                                    _triggerNextResult) break;
                                Thread.Sleep(10);
                            }
                            if (sw.ElapsedMilliseconds >= testWaitTime)
                            {
                                System.Diagnostics.Debug.WriteLine($"[TEST] Timeout {k}→{i}, retry");
                                _serialPort.SendCommand(k.ToString() + i.ToString());
                                sw.Restart();
                                while (sw.ElapsedMilliseconds < testWaitTime)
                                {
                                    if (_currentStart == _rgbLevels[k] &&
                                        _currentEnd   == _rgbLevels[i] &&
                                        _triggerNextResult) break;
                                    Thread.Sleep(10);
                                }
                            }
                            _triggerNextResult = false;
                            if (!_testRunning) break;
                            Thread.Sleep(100);
                        }
                        if (!_testRunning) break;
                        Thread.Sleep(100);
                    }
                    if (!_testRunning) break;

                    Thread.Sleep(200);

                    // runComplete() equivalent — save this run's results
                    StatusChanged?.Invoke(this, $"Run {r + 1}/{_totalRuns} complete");
                    System.Diagnostics.Debug.WriteLine($"[TEST] Run {r + 1} done, {_singleResults.Count} samples");
                    _allRunResults.Add(new List<RawResultData>(_singleResults));
                    if (r + 1 < _results.Count)
                    {
                        // keep _results[r+1] ready for next run's parser writes
                    }

                    Thread.Sleep(500); // matches original Thread.Sleep(500) after runComplete()
                    currentRun++;
                    _singleResults.Clear();

                    ProgressChanged?.Invoke(this, (r + 1) * 100 / _totalRuns);
                }

                if (!_testRunning) break;

                // Original: port.Write("X"); testRunning = false;
                _serialPort.CancelTest();
                _testRunning = false;
            }
        }

        // ══════════════════════════════════════════════════════════════════════
        //  Serial message handler (runs on serial read thread)
        // ══════════════════════════════════════════════════════════════════════
        private void OnRawMessage(object? sender, string msg)
        {
            try
            {
                if (msg.StartsWith("Results", StringComparison.OrdinalIgnoreCase))
                {
                    ParseResultData(msg);
                }
                else if (msg.StartsWith("Gamma", StringComparison.OrdinalIgnoreCase))
                {
                    ParseGammaData(msg);
                }
                else if (msg.Contains("TL", StringComparison.OrdinalIgnoreCase))
                {
                    ParseTestLatency(msg);
                }
                else if (msg.Contains("G Test"))
                {
                    if (msg.Contains("Starting"))
                    {
                        _gammaData.Clear(); // matches original gamma.Clear()
                        _gammaRawData.Clear();
                        _gammaTest = true;
                        StatusChanged?.Invoke(this, "Running gamma calibration...");
                    }
                    else if (msg.Contains("Complete"))
                    {
                        _gammaTest = false;
                        StatusChanged?.Invoke(this, "Gamma calibration complete");
                    }
                }
                else if (msg.Contains("Test Started"))
                {
                    _testStarted = true;
                    StatusChanged?.Invoke(this, "Test started — running gamma...");
                }
                else if (msg.Contains("NEXT"))
                {
                    _triggerNextResult = true;
                }
                else if (msg.Contains("TEST CANCELLED"))
                {
                    _gammaTest   = false; // unblock RunTest thread if stuck in gamma wait
                    _testRunning = false;
                    _cts?.Cancel();
                    StatusChanged?.Invoke(this, $"Test cancelled by board: {msg}");
                    TestCancelled?.Invoke(this, EventArgs.Empty);
                }
                else if (msg.Contains("ABL", StringComparison.OrdinalIgnoreCase) &&
                         msg.Contains("warning", StringComparison.OrdinalIgnoreCase))
                {
                    // New firmware: Auto Brightness Limiting warning — light level too high/low
                    // Board may cancel the gamma phase; unblock the gamma wait and surface to UI
                    _gammaTest = false;
                    StatusChanged?.Invoke(this, $"ABL warning: {msg}");
                    ErrorOccurred?.Invoke(this, $"ABL Warning — check sensor placement: {msg}");
                    System.Diagnostics.Debug.WriteLine($"[TEST] ABL warning: {msg}");
                }
                else if (msg.Contains("Ready to test", StringComparison.OrdinalIgnoreCase))
                {
                    _testMode = true;
                    StatusChanged?.Invoke(this, "Board ready — press button to start");
                }
                else if (msg.Contains("RGB Array"))
                {
                    ParseRGBArray(msg);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"OnRawMessage error: {ex.Message}");
            }
        }

        // ══════════════════════════════════════════════════════════════════════
        //  Parsers — match original Main.cs parsing exactly
        // ══════════════════════════════════════════════════════════════════════

        // Original: message.Remove(0, 9) → "Results: " is 9 chars
        private void ParseResultData(string msg)
        {
            try
            {
                // "Results: startRGB,endRGB,timeTaken,sampleCount,s0,s1,..."
                string data = msg.Remove(0, 9); // strips "Results: "
                var vals = ParseIntArray(data);
                if (vals.Length < 4) return;

                var raw = new RawResultData
                {
                    StartingRGB = vals[0],
                    EndRGB      = vals[1],
                    TimeTaken   = vals[2],
                    SampleCount = vals[3],
                    SampleTime  = vals[3] > 0 ? (double)vals[2] / vals[3] : 0,
                    Samples     = new List<int>(vals.Skip(4))
                };

                // Matches original: results[currentRun].Add(rawResult); currentStart = ...; currentEnd = ...;
                // We use _results[0] for all runs (indexed by run later)
                if (_results.Count > 0) _results[0].Add(raw);
                _singleResults.Add(raw);

                _currentStart = raw.StartingRGB;
                _currentEnd   = raw.EndRGB;

                System.Diagnostics.Debug.WriteLine(
                    $"[TEST] Result {raw.StartingRGB}→{raw.EndRGB} ({raw.Samples.Count} samples)");
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"ParseResult: {ex.Message}"); }
        }

        // Original: message.Remove(0, 7) → "Gamma: " is 7 chars; gamma.Add(intValues)
        private void ParseGammaData(string msg)
        {
            try
            {
                string data = msg.Remove(0, 7); // strips "Gamma: "
                var vals = ParseIntArray(data);
                if (vals.Length < 5) return;

                _gammaData.Add(new GammaResult
                {
                    RGB        = vals[0],
                    LightLevel = (int)vals.Skip(4).Average()
                });
                _gammaRawData.Add(vals);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"ParseGamma: {ex.Message}"); }
        }

        private void ParseTestLatency(string msg)
        {
            try
            {
                int idx = msg.IndexOf("TL", StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return;
                string data = msg[(idx + 2)..].TrimStart(':', ' ');
                var vals = ParseIntArray(data);
                if (vals.Length == 0) return;

                _testLatency.AddRange(vals);
                System.Diagnostics.Debug.WriteLine($"[TEST] TL samples: {vals.Length}");
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"ParseTL: {ex.Message}"); }
        }

        // Original: message.Remove(0, 10) then split by ','
        private void ParseRGBArray(string msg)
        {
            try
            {
                int ci = msg.IndexOf(':');
                if (ci < 0) return;
                var vals = ParseIntArray(msg[(ci + 1)..].Trim());
                if (vals.Length < 2) return;
                _rgbLevels.Clear();
                _rgbLevels.AddRange(vals);
                System.Diagnostics.Debug.WriteLine($"[TEST] RGBArr: [{string.Join(",", _rgbLevels)}]");
            }
            catch { }
        }

        // Shared int[] parser — matches original split-and-parse pattern
        private static int[] ParseIntArray(string data)
        {
            var parts = data.Split(',');
            var list  = new List<int>(parts.Length);
            for (int i = 0; i < parts.Length - 1; i++) // -1 skips trailing empty from trailing comma
            {
                string v = parts[i].Trim();
                if (v == "0") { list.Add(0); continue; }
                if (v.Length > 0 && int.TryParse(v, out int n)) list.Add(n);
            }
            return list.ToArray();
        }

        // ══════════════════════════════════════════════════════════════════════
        //  Helpers
        // ══════════════════════════════════════════════════════════════════════

        public void CancelTest()
        {
            _testRunning = false;
            _serialPort.CancelTest();
            _cts?.Cancel();
            KillGame();
            TestCancelled?.Invoke(this, EventArgs.Empty);
        }

        private static void KillGame()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("ResponseTimeTest-Win64-Shipping"))
                    try { p.Kill(); } catch { }
            }
            catch { }
        }

        private List<ProcessedResult> ProcessResults()
        {
            try
            {
                var runs = _allRunResults.Count > 0 ? _allRunResults
                         : new List<List<RawResultData>> { _singleResults };
                var rawResults = GetAllRawResults(runs);
                var gammaTable = _gammaRawData.Count > 0
                    ? _processData.ProcessGammaTable(_gammaRawData, rawResults)
                    : null;
                int startDelay = _processData.ProcessTestLatency(_testLatency);
                var rt = _processData.CreateDefaultRtMethod();
                var os = _processData.CreateDefaultOsMethod();
                var settings = new RunSettings
                {
                    RefreshRate = GetSelectedRefreshRate(),
                    FPSLimit = GetSelectedFpsKey(),
                    VSync = _settingsService.Settings.VSyncState,
                    RtMethod = rt,
                    OsMethod = os,
                    MovingAverageSize = _settingsService.Settings.MovingAverageSize,
                    AddedDelay = HasAddedDelay()
                };
                return _processData.ProcessAndAverage(runs, settings, gammaTable, startDelay);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ProcessResults: {ex.Message}");
                return new List<ProcessedResult>();
            }
        }

        private List<RawResultData> GetAllRawResults(List<List<RawResultData>>? runs = null)
        {
            runs ??= _allRunResults.Count > 0 ? _allRunResults : new List<List<RawResultData>> { _singleResults };
            return runs.SelectMany(r => r).ToList();
        }

        private int GetSelectedRefreshRate()
        {
            try
            {
                var displays = _displayService.GetDisplays();
                int index = Math.Clamp(_settingsService.Settings.SelectedMonitorIndex, 0, Math.Max(0, displays.Count - 1));
                if (displays.Count > 0 && displays[index].Freq > 0) return displays[index].Freq;
            }
            catch { }
            return _displayService.GetPrimaryRefreshRate();
        }

        private bool HasAddedDelay()
        {
            int start = _testLatency.FindIndex(v => v > 8000);
            return start >= 0 && start < 500;
        }

        private int GetSelectedFpsKey()
        {
            int idx = Math.Clamp(_settingsService.Settings.SelectedFPSIndex, 0, 12);
            return idx switch
            {
                0 => 49,
                1 => 234,
                2 => 225,
                3 => 226,
                4 => 50,
                5 => 51,
                6 => 52,
                7 => 53,
                8 => 54,
                9 => 55,
                10 => 56,
                11 => 57,
                _ => 48,
            };
        }

        private async Task PrepareGameWindowAsync(Process? gameProcess, bool vsync, CancellationToken token)
        {
            if (gameProcess == null) return;

            try
            {
                gameProcess.WaitForInputIdle(5000);
            }
            catch { }

            IntPtr hwnd = IntPtr.Zero;
            for (int i = 0; i < 50; i++)
            {
                if (token.IsCancellationRequested) return;

                try
                {
                    gameProcess.Refresh();
                    hwnd = gameProcess.MainWindowHandle;
                    if (hwnd != IntPtr.Zero) break;
                }
                catch { }

                await Task.Delay(100, token);
            }

            if (hwnd == IntPtr.Zero) return;

            NativeMethods.ShowWindowAsync(hwnd, NativeMethods.SW_RESTORE);
            NativeMethods.SetForegroundWindow(hwnd);
            await Task.Delay(800, token);

            SendFpsSelectionToGame();
            await Task.Delay(100, token);

            SendVirtualKey(vsync ? NativeMethods.VK_PRIOR : NativeMethods.VK_NEXT);
            await Task.Delay(100, token);

            SendVirtualKey(HasAddedDelay() ? NativeMethods.VK_HOME : NativeMethods.VK_END);
        }

        private void SendFpsSelectionToGame()
        {
            int idx = Math.Clamp(_settingsService.Settings.SelectedFPSIndex, 0, 12);
            short vk = idx switch
            {
                0 => NativeMethods.VK_1,
                1 => NativeMethods.VK_NUMPAD0,
                2 => NativeMethods.VK_NUMPAD1,
                3 => NativeMethods.VK_NUMPAD2,
                4 => NativeMethods.VK_2,
                5 => NativeMethods.VK_3,
                6 => NativeMethods.VK_4,
                7 => NativeMethods.VK_5,
                8 => NativeMethods.VK_6,
                9 => NativeMethods.VK_7,
                10 => NativeMethods.VK_8,
                11 => NativeMethods.VK_9,
                _ => NativeMethods.VK_0,
            };

            SendVirtualKey(vk);
        }

        private static void SendVirtualKey(short vk)
        {
            NativeMethods.INPUT[] inputs =
            {
                NativeMethods.CreateKeyInput(vk, false),
                NativeMethods.CreateKeyInput(vk, true)
            };
            NativeMethods.SendInput((uint)inputs.Length, inputs, NativeMethods.INPUT.Size);
        }

        /// <summary>
        /// Build UE4 launch args based on the selected monitor and window size.
        /// Mode 0 = original fullscreen behavior; Mode 1/2/3 = windowed on selected display.
        /// </summary>
        private string BuildGameArgs()
        {
            int mode = _settingsService.Settings.WindowedMode;
            var display = GetSelectedDisplay();
            int screenX = display?.X ?? 0;
            int screenY = display?.Y ?? 0;
            int screenW = display?.Width > 0 ? display.Width : NativeMethods.GetSystemMetrics(0);
            int screenH = display?.Height > 0 ? display.Height : NativeMethods.GetSystemMetrics(1);
            if (screenW <= 0) screenW = 1920;
            if (screenH <= 0) screenH = 1080;

            if (mode == 0)
            {
                return display is { IsPrimary: false }
                    ? $"WinX={screenX} WinY={screenY}"
                    : string.Empty;
            }

            double factor = mode switch
            {
                1 => 0.50,
                2 => 0.25,
                _ => 0.10
            };

            int w = Math.Max(320, (int)(screenW * factor));
            int h = Math.Max(240, (int)(screenH * factor));

            int x = screenX + (screenW - w) / 2;
            int y = screenY + (screenH - h) / 2;

            return $"-WINDOWED ResX={w} ResY={h} WinX={x} WinY={y}";
        }

        private DisplayInfo? GetSelectedDisplay()
        {
            var displays = _displayService.GetDisplays();
            if (displays.Count == 0) return null;
            int selectedDisplay = Math.Clamp(_settingsService.Settings.SelectedMonitorIndex, 0, displays.Count - 1);
            return displays[selectedDisplay];
        }

        private string FindGameExe()
        {
            if (!string.IsNullOrEmpty(GameExePath) && File.Exists(GameExePath))
                return GameExePath;

            string appDir = AppContext.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(appDir, "OSRTT UE4", "ResponseTimeTest.exe"),
                Path.Combine(appDir, "..", "OSRTT UE4", "ResponseTimeTest.exe"),
                Path.Combine(appDir, "..", "..", "OSRTT UE4", "ResponseTimeTest.exe"),
                @"C:\OSRTT Launcher\OSRTT UE4\ResponseTimeTest.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                             "OSRTT", "OSRTT UE4", "ResponseTimeTest.exe"),
            };
            foreach (string c in candidates)
                if (File.Exists(Path.GetFullPath(c))) return Path.GetFullPath(c);

            return candidates[0];
        }

        public void Dispose()
        {
            _serialPort.RawMessageReceived -= OnRawMessage;
            _cts?.Cancel();
            _cts?.Dispose();
            _gameProcess?.Dispose();
        }
    }

    internal static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern int GetSystemMetrics(int nIndex);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        internal struct INPUT
        {
            public uint type;
            public InputUnion U;

            public static int Size => System.Runtime.InteropServices.Marshal.SizeOf<INPUT>();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        internal struct InputUnion
        {
            [System.Runtime.InteropServices.FieldOffset(0)]
            public KEYBDINPUT ki;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        internal struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        internal const uint INPUT_KEYBOARD = 1;
        internal const uint KEYEVENTF_KEYUP = 0x0002;
        internal const int SW_RESTORE = 9;

        internal const short VK_0 = 0x30;
        internal const short VK_1 = 0x31;
        internal const short VK_2 = 0x32;
        internal const short VK_3 = 0x33;
        internal const short VK_4 = 0x34;
        internal const short VK_5 = 0x35;
        internal const short VK_6 = 0x36;
        internal const short VK_7 = 0x37;
        internal const short VK_8 = 0x38;
        internal const short VK_9 = 0x39;
        internal const short VK_HOME = 0x24;
        internal const short VK_END = 0x23;
        internal const short VK_PRIOR = 0x21;
        internal const short VK_NEXT = 0x22;
        internal const short VK_NUMPAD0 = 0x60;
        internal const short VK_NUMPAD1 = 0x61;
        internal const short VK_NUMPAD2 = 0x62;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        internal static INPUT CreateKeyInput(short vk, bool keyUp)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = (ushort)vk,
                        wScan = 0,
                        dwFlags = keyUp ? KEYEVENTF_KEYUP : 0,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
        }
    }
}
