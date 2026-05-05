using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using OSRTT_WinUI3.Models;

namespace OSRTT_WinUI3.Services
{
    /// <summary>
    /// Service for saving, loading, and exporting test results.
    /// </summary>
    public class ResultsService
    {
        private static readonly string ResultsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OSRTT-WinUI3", "Results");

        private readonly ProcessDataService _processData;

        public string ResultsDirectory => ResultsDir;

        public ResultsService(ProcessDataService processData)
        {
            _processData = processData;
            Directory.CreateDirectory(ResultsDir);
        }

        /// <summary>
        /// Save a completed test run to disk.
        /// Matches original runComplete() output:
        ///   001-RAW-OSRTT.csv  — raw ADC samples (per run, matches original format)
        ///   001-FULL-OSRTT.csv — processed results (IRT/PRT/CRT/Overshoot/Visual Response Rating)
        ///   result.json        — full serialized result for reload
        /// </summary>
        public string SaveResult(TestRunResult result)
        {
            string monitorTag = string.IsNullOrWhiteSpace(result.MonitorName) ? "OSRTT"
                              : result.MonitorName.Replace(" ", "-").Replace("\\", "").Replace("/", "");
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            string runDir = Path.Combine(ResultsDir, $"{timestamp}_{monitorTag}");
            Directory.CreateDirectory(runDir);

            // ── RAW CSV — matches original 001-RAW-OSRTT.csv format ──────────
            // Format: TL rows, gamma rows, then startRGB,endRGB,timeTaken,sampleCount,s0,s1,...
            string rawPath = Path.Combine(runDir, "001-RAW-OSRTT.csv");
            var rawCsv = new StringBuilder();
            if (result.TestLatency.Count > 0)
            {
                rawCsv.AppendLine(string.Join(",", result.TestLatency));
            }
            foreach (var g in result.GammaRawData)
            {
                rawCsv.AppendLine(string.Join(",", g));
            }
            foreach (var r in result.RawResults)
            {
                rawCsv.Append($"{r.StartingRGB},{r.EndRGB},{r.TimeTaken},{r.SampleCount},");
                rawCsv.AppendLine(string.Join(",", r.Samples));
            }
            File.WriteAllText(rawPath, rawCsv.ToString());

            // ── FULL processed CSV — matches original FULL-OSRTT.csv format ──
            string fullPath = Path.Combine(runDir, "001-FULL-OSRTT.csv");
            var fullCsv = new StringBuilder();
            fullCsv.AppendLine("Starting RGB,End RGB,Complete Response Time (ms),Initial Response Time - RGB10 (ms),Perceived Response Time - RGB10 (ms),Overshoot (RGB),Visual Response Rating,Input Lag (ms)");
            foreach (var r in result.ProcessedResults)
            {
                fullCsv.AppendLine(
                    $"{r.StartingRGB},{r.EndRGB},{r.CompTime:F1}," +
                    $"{r.InitTime:F1},{r.PerTime:F1},{r.Overshoot:F1}," +
                    $"{r.VisualResponseRating:F1},{r.InputLag:F1}");
            }
            File.WriteAllText(fullPath, fullCsv.ToString());

            // ── JSON summary for reload ────────────────────────────────────────
            string jsonPath = Path.Combine(runDir, "result.json");
            File.WriteAllText(jsonPath, JsonConvert.SerializeObject(result, Formatting.Indented));

            return runDir;
        }

        /// <summary>
        /// Load all saved test runs from disk.
        /// </summary>
        public List<TestRunSummary> LoadResultSummaries()
        {
            var summaries = new List<TestRunSummary>();
            if (!Directory.Exists(ResultsDir)) return summaries;

            foreach (string dir in Directory.GetDirectories(ResultsDir).OrderByDescending(d => d))
            {
                string jsonPath = Path.Combine(dir, "result.json");
                if (File.Exists(jsonPath))
                {
                    try
                    {
                        string json = File.ReadAllText(jsonPath);
                        var result = JsonConvert.DeserializeObject<TestRunResult>(json);
                        if (result != null)
                        {
                            summaries.Add(new TestRunSummary
                            {
                                DirectoryPath = dir,
                                DateAndTime = result.DateAndTime,
                                MonitorName = result.MonitorName,
                                RefreshRate = result.RefreshRate,
                                ResultCount = result.ProcessedResults.Count,
                                AverageCompleteTime = result.ProcessedResults.Any()
                                    ? result.ProcessedResults.Average(r => r.CompTime) : 0
                            });
                        }
                    }
                    catch { }
                }
            }
            return summaries;
        }

        /// <summary>
        /// Load a full test result by directory path.
        /// </summary>
        public TestRunResult? LoadResult(string directoryPath)
        {
            string jsonPath = Path.Combine(directoryPath, "result.json");
            if (File.Exists(jsonPath))
            {
                string json = File.ReadAllText(jsonPath);
                return JsonConvert.DeserializeObject<TestRunResult>(json);
            }
            return null;
        }

        public TestRunResult ImportOriginalRaw(string rawPath)
        {
            if (File.Exists(rawPath) && rawPath.Contains("-RAW-OSRTT", StringComparison.OrdinalIgnoreCase))
            {
                string siblingFull = Path.Combine(
                    Path.GetDirectoryName(rawPath) ?? string.Empty,
                    Path.GetFileName(rawPath).Replace("-RAW-OSRTT", "-FULL-OSRTT", StringComparison.OrdinalIgnoreCase));
                if (File.Exists(siblingFull))
                    return ImportOriginalFull(siblingFull);
            }

            if (rawPath.Contains("FULL-OSRTT", StringComparison.OrdinalIgnoreCase)
                || (!rawPath.Contains("RAW", StringComparison.OrdinalIgnoreCase)
                    && !rawPath.Contains("GAMMA", StringComparison.OrdinalIgnoreCase)
                    && !rawPath.Contains("INPUT", StringComparison.OrdinalIgnoreCase)))
            {
                return ImportOriginalFull(rawPath);
            }

            if (Directory.Exists(rawPath))
            {
                string[] rawFiles = Directory.GetFiles(rawPath, "*-RAW-OSRTT.csv");
                string[] fullFiles = Directory.GetFiles(rawPath, "*-FULL-OSRTT.csv");
                if (fullFiles.Length > 0)
                    return ImportOriginalFull(fullFiles.OrderBy(f => f).First());
                if (rawFiles.Length == 0)
                    throw new FileNotFoundException("No RAW-OSRTT.csv or FULL-OSRTT.csv file found in the selected folder.", rawPath);
                rawPath = rawFiles.OrderBy(f => f).First();
            }

            if (!File.Exists(rawPath))
                throw new FileNotFoundException("RAW file not found.", rawPath);

            List<int> testLatency = new();
            List<int[]> gammaRaw = new();
            List<RawResultData> rawResults = new();
            RunSettings settings = CreateDefaultImportedSettings();

            foreach (string fullLine in File.ReadLines(rawPath))
            {
                if (string.IsNullOrWhiteSpace(fullLine)) continue;
                if (fullLine.Contains("{"))
                {
                    settings = ParseOriginalRunSettings(fullLine, settings);
                    continue;
                }

                int[] line = ParseCsvIntLine(fullLine);
                if (line.Length < 4) continue;

                if (line[0] == 1000)
                {
                    testLatency.AddRange(line);
                }
                else if (line[0] == line[1])
                {
                    gammaRaw.Add(line);
                }
                else
                {
                    rawResults.Add(new RawResultData
                    {
                        StartingRGB = line[0],
                        EndRGB = line[1],
                        TimeTaken = line[2],
                        SampleCount = line[3],
                        SampleTime = (double)line[2] / line[3],
                        Samples = line.Skip(4).ToList()
                    });
                }
            }

            List<List<RawResultData>> runs = new() { rawResults };
            List<GammaResult>? gammaTable = gammaRaw.Count > 0
                ? _processData.ProcessGammaTable(gammaRaw, rawResults)
                : null;
            int startDelay = _processData.ProcessTestLatency(testLatency);
            List<ProcessedResult> processed = _processData.ProcessAndAverage(runs, settings, gammaTable, startDelay);

            return new TestRunResult
            {
                RunName = Path.GetFileName(Path.GetDirectoryName(rawPath)) ?? Path.GetFileName(rawPath),
                DateAndTime = File.GetLastWriteTime(rawPath).ToString("yyyy-MM-dd HH:mm:ss"),
                MonitorName = settings.MonitorName,
                RefreshRate = settings.RefreshRate,
                FPSLimit = settings.FPSLimit,
                VSync = settings.VSync,
                TestLatency = testLatency,
                GammaRawData = gammaRaw,
                RawResults = rawResults,
                ProcessedResults = processed
            };
        }

        public TestRunResult ImportOriginalFull(string fullPath)
        {
            if (Directory.Exists(fullPath))
            {
                string[] fullFiles = Directory.GetFiles(fullPath, "*-FULL-OSRTT.csv");
                if (fullFiles.Length == 0)
                    throw new FileNotFoundException("No FULL-OSRTT.csv file found in the selected folder.", fullPath);
                fullPath = fullFiles.OrderBy(f => f).First();
            }

            if (!File.Exists(fullPath))
                throw new FileNotFoundException("FULL file not found.", fullPath);

            List<ProcessedResult> processed = new();
            RunSettings settings = CreateDefaultImportedSettings();

            foreach (string fullLine in File.ReadLines(fullPath))
            {
                if (string.IsNullOrWhiteSpace(fullLine)) continue;
                if (fullLine.Contains("{"))
                {
                    settings = ParseOriginalRunSettings(fullLine, settings);
                    continue;
                }
                if (fullLine.Contains("RGB", StringComparison.OrdinalIgnoreCase)) continue;

                double[] values = ParseCsvDoubleLine(fullLine);
                if (values.Length < 7) continue;

                processed.Add(new ProcessedResult
                {
                    StartingRGB = (int)values[0],
                    EndRGB = (int)values[1],
                    CompTime = values[2],
                    InitTime = values[3],
                    PerTime = values[4],
                    Overshoot = values[5],
                    VisualResponseRating = values[6],
                    InputLag = values.Length > 7 ? values[7] : 0
                });
            }

            return new TestRunResult
            {
                RunName = Path.GetFileName(Path.GetDirectoryName(fullPath)) ?? Path.GetFileName(fullPath),
                DateAndTime = settings.DateAndTime.Length > 0
                    ? settings.DateAndTime
                    : File.GetLastWriteTime(fullPath).ToString("yyyy-MM-dd HH:mm:ss"),
                MonitorName = settings.MonitorName,
                RefreshRate = settings.RefreshRate,
                FPSLimit = settings.FPSLimit,
                VSync = settings.VSync,
                ProcessedResults = processed
            };
        }

        private static int[] ParseCsvIntLine(string line)
        {
            string[] parts = line.Split(',');
            List<int> values = new(parts.Length);
            foreach (string part in parts)
            {
                string value = part.Trim();
                if (value.Length == 0 || value.Contains('.')) continue;
                if (int.TryParse(value, out int parsed)) values.Add(parsed);
            }
            return values.ToArray();
        }

        private static double[] ParseCsvDoubleLine(string line)
        {
            string[] parts = line.Split(',');
            List<double> values = new(parts.Length);
            foreach (string part in parts)
            {
                string value = part.Trim();
                if (value.Length == 0) continue;
                if (double.TryParse(value, out double parsed)) values.Add(parsed);
            }
            return values.ToArray();
        }

        private static RunSettings CreateDefaultImportedSettings() => new()
        {
            RefreshRate = 240,
            FPSLimit = 1000,
            VSync = true,
            RtMethod = new RtMethods
            {
                Name = "RGB 10 Tolerance",
                Tolerance = 10,
                GammaCorrected = true,
                Percentage = false
            },
            OsMethod = new OsMethods
            {
                Name = "RGB Values",
                GammaCorrected = true,
                EndPercent = false,
                RangePercent = false
            },
            MovingAverageSize = 0
        };

        private static RunSettings ParseOriginalRunSettings(string json, RunSettings fallback)
        {
            try
            {
                var legacy = JsonConvert.DeserializeObject<LegacyRunSettings>(json);
                if (legacy == null) return fallback;

                return new RunSettings
                {
                    RunName = legacy.RunName ?? string.Empty,
                    DateAndTime = legacy.DateAndTime ?? string.Empty,
                    MonitorName = legacy.MonitorName ?? string.Empty,
                    EDIDProductCode = legacy.EDIDProductcode ?? string.Empty,
                    RefreshRate = legacy.RefreshRate != 0 ? legacy.RefreshRate : fallback.RefreshRate,
                    Resolution = legacy.Resolution ?? string.Empty,
                    FPSLimit = legacy.FPSLimit != 0 ? legacy.FPSLimit : fallback.FPSLimit,
                    VSync = legacy.Vsync,
                    OverdriveMode = legacy.OverdriveMode ?? string.Empty,
                    Mode = legacy.Mode,
                    ExtraInfo = legacy.ExtraInfo ?? string.Empty,
                    MovingAverageSize = legacy.MovingAverageSize,
                    AddedDelay = legacy.AddedDelay,
                    RtMethod = new RtMethods
                    {
                        Type = legacy.rtMethod?.Type ?? string.Empty,
                        Name = legacy.rtMethod?.Name ?? "RGB 10 Tolerance",
                        Tolerance = legacy.rtMethod?.Tolerance ?? 10,
                        GammaCorrected = legacy.rtMethod?.gammaCorrected ?? true,
                        Percentage = legacy.rtMethod?.percentage ?? false
                    },
                    OsMethod = new OsMethods
                    {
                        Type = legacy.osMethod?.Type ?? string.Empty,
                        Name = legacy.osMethod?.Name ?? "RGB Values",
                        EndPercent = legacy.osMethod?.endPercent ?? false,
                        RangePercent = legacy.osMethod?.rangePercent ?? false,
                        GammaCorrected = legacy.osMethod?.gammaCorrected ?? true
                    }
                };
            }
            catch
            {
                return fallback;
            }
        }

        private sealed class LegacyRunSettings
        {
            public string? RunName { get; set; }
            public string? DateAndTime { get; set; }
            public string? MonitorName { get; set; }
            public string? EDIDProductcode { get; set; }
            public int RefreshRate { get; set; }
            public string? Resolution { get; set; }
            public int FPSLimit { get; set; }
            public bool Vsync { get; set; }
            public string? OverdriveMode { get; set; }
            public int Mode { get; set; }
            public LegacyRtMethod? rtMethod { get; set; }
            public LegacyOsMethod? osMethod { get; set; }
            public string? ExtraInfo { get; set; }
            public int MovingAverageSize { get; set; }
            public bool AddedDelay { get; set; }
        }

        private sealed class LegacyRtMethod
        {
            public string? Type { get; set; }
            public string? Name { get; set; }
            public int Tolerance { get; set; }
            public bool gammaCorrected { get; set; }
            public bool percentage { get; set; }
        }

        private sealed class LegacyOsMethod
        {
            public string? Type { get; set; }
            public string? Name { get; set; }
            public bool endPercent { get; set; }
            public bool rangePercent { get; set; }
            public bool gammaCorrected { get; set; }
        }
    }

    /// <summary>
    /// Represents a complete test run with all processed results.
    /// </summary>
    public class TestRunResult
    {
        public string RunName { get; set; } = "";
        public string DateAndTime { get; set; } = "";
        public string MonitorName { get; set; } = "";
        public int RefreshRate { get; set; }
        public int FPSLimit { get; set; }
        public bool VSync { get; set; }
        public List<int> TestLatency { get; set; } = new();
        public List<int[]> GammaRawData { get; set; } = new();
        public List<ProcessedResult> ProcessedResults { get; set; } = new();
        public List<RawResultData> RawResults { get; set; } = new();
    }

    /// <summary>
    /// Lightweight summary for listing results.
    /// </summary>
    public class TestRunSummary
    {
        public string DirectoryPath { get; set; } = "";
        public string DateAndTime { get; set; } = "";
        public string MonitorName { get; set; } = "";
        public int RefreshRate { get; set; }
        public int ResultCount { get; set; }
        public double AverageCompleteTime { get; set; }
    }
}
