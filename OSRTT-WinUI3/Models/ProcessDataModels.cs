using System;
using System.Collections.Generic;

namespace OSRTT_WinUI3.Models
{
    /// <summary>
    /// Response time measurement methods
    /// </summary>
    public class RtMethods
    {
        public string Type { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Tolerance { get; set; }
        public bool GammaCorrected { get; set; }
        public bool Percentage { get; set; }
    }

    /// <summary>
    /// Overshoot measurement methods
    /// </summary>
    public class OsMethods
    {
        public string Type { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool EndPercent { get; set; }
        public bool RangePercent { get; set; }
        public bool GammaCorrected { get; set; }
    }

    /// <summary>
    /// Result selection for processing
    /// </summary>
    public class ResultSelection
    {
        public int ArrayIndex { get; set; }
        public int ResultIndex { get; set; }
        public RtMethods? RtStyle { get; set; }
        public OsMethods? OsStyle { get; set; }
    }

    /// <summary>
    /// Graph result data point
    /// </summary>
    public class GraphResult
    {
        public double Time { get; set; }
        public int StartIndex { get; set; }
        public int EndIndex { get; set; }
        public double Overshoot { get; set; }
        public int Offset { get; set; }
    }

    /// <summary>
    /// Processed result for a single transition
    /// </summary>
    public class ProcessedResult
    {
        public int StartingRGB { get; set; }
        public int EndRGB { get; set; }
        public double SampleTime { get; set; }
        public double InitTime { get; set; }
        public int InitStartIndex { get; set; }
        public int InitEndIndex { get; set; }
        public double PerTime { get; set; }
        public int PerStartIndex { get; set; }
        public int PerEndIndex { get; set; }
        public double CompTime { get; set; }
        public int CompStartIndex { get; set; }
        public int CompEndIndex { get; set; }
        public double Overshoot { get; set; }
        public double OvershootRGB { get; set; }
        public double VisualResponseRating { get; set; }
        public double InputLag { get; set; }
        public int Offset { get; set; }
    }

    /// <summary>
    /// Raw result data from the device
    /// </summary>
    public class RawResultData
    {
        public int StartingRGB { get; set; }
        public int EndRGB { get; set; }
        public int TimeTaken { get; set; }
        public int SampleCount { get; set; }
        public double SampleTime { get; set; }
        public List<int> Samples { get; set; } = new();
        public int NoiseLevel { get; set; }
    }

    /// <summary>
    /// Gamma measurement result
    /// </summary>
    public class GammaResult
    {
        public int RGB { get; set; }
        public int LightLevel { get; set; }
    }

    /// <summary>
    /// Run settings configuration
    /// </summary>
    public class RunSettings
    {
        public string RunName { get; set; } = string.Empty;
        public string DateAndTime { get; set; } = string.Empty;
        public string MonitorName { get; set; } = string.Empty;
        public string EDIDProductCode { get; set; } = string.Empty;
        public int RefreshRate { get; set; }
        public string Resolution { get; set; } = string.Empty;
        public int FPSLimit { get; set; }
        public bool VSync { get; set; }
        public string OverdriveMode { get; set; } = string.Empty;
        public int Mode { get; set; }
        public RtMethods? RtMethod { get; set; }
        public OsMethods? OsMethod { get; set; }
        public string ExtraInfo { get; set; } = string.Empty;
        public int MovingAverageSize { get; set; }
        public bool AddedDelay { get; set; }
    }

    /// <summary>
    /// Normalised gamma data
    /// </summary>
    public class NormalisedGamma
    {
        public double GammaTitle { get; set; }
        public List<double> NormalisedData { get; set; } = new();
    }

    /// <summary>
    /// VRR (Variable Refresh Rate) key data
    /// </summary>
    public class VrrKey
    {
        public string Name { get; set; } = string.Empty;
        public int Type { get; set; }
        public double Best { get; set; }
        public double Middle { get; set; }
        public double Worst { get; set; }
    }

    /// <summary>
    /// Represents a discovered OSRTT device on a COM port.
    /// </summary>
    public class DeviceInfo
    {
        public string PortName { get; set; } = string.Empty;
        public double FirmwareVersion { get; set; }
        public int BoardType { get; set; }
        public string SerialNumber { get; set; } = string.Empty;
        public bool IsConnected { get; set; }

        public string BoardTypeName => BoardType switch
        {
            0 => "OSRTT V1 (Full)",
            1 => "OSRTT Pro",
            2 => "OSRTT Expert",
            _ => "Unknown"
        };
    }

    /// <summary>
    /// Display information
    /// </summary>
    public class DisplayInfo
    {
        public string Name { get; set; } = string.Empty;
        public int Freq { get; set; }
        public string Resolution { get; set; } = string.Empty;
        public string Connection { get; set; } = string.Empty;
        public string ManufacturerCode { get; set; } = string.Empty;
        public string EDIDModel { get; set; } = string.Empty;
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool IsPrimary { get; set; }
    }

    /// <summary>
    /// FPS limit option
    /// </summary>
    public class FpsOption
    {
        public string FPSValue { get; set; } = string.Empty;
        public string Key { get; set; } = string.Empty;
        public string CKey { get; set; } = string.Empty;
    }

    /// <summary>
    /// Input lag raw result
    /// </summary>
    public class RawInputLagResult
    {
        public int TimeTaken { get; set; }
        public int SampleCount { get; set; }
        public double SampleTime { get; set; }
        public List<int> Samples { get; set; } = new();
        public double ClickTime { get; set; }
        public int ClickIndex { get; set; }
    }

    /// <summary>
    /// Processed input lag result
    /// </summary>
    public class InputLagResult
    {
        public double ClickTime { get; set; }
        public double ResponseTime { get; set; }
        public int ClickIndex { get; set; }
        public int ResponseIndex { get; set; }
    }

    /// <summary>
    /// Normalised gamma table (static data from original project)
    /// </summary>
    public static class GammaTable
    {
        public static List<NormalisedGamma> NormalGamma => new()
        {
            new NormalisedGamma
            {
                GammaTitle = 1.6,
                NormalisedData = new List<double> {0,0.013,0.040,0.076,0.121,0.172,0.231,0.295,0.366,0.442,0.523,0.609,0.700,0.795,0.895,1,1.109,1.222,1.339}
            },
            new NormalisedGamma
            {
                GammaTitle = 1.8,
                NormalisedData = new List<double> {0,0.008,0.027,0.055,0.093,0.138,0.192,0.254,0.323,0.399,0.482,0.572,0.669,0.773,0.883,1,1.123,1.253,1.388}
            },
            new NormalisedGamma
            {
                GammaTitle = 2.0,
                NormalisedData = new List<double> {0,0.004,0.018,0.040,0.071,0.111,0.160,0.218,0.284,0.360,0.444,0.538,0.640,0.751,0.871,1,1.138,1.284,1.440}
            },
            new NormalisedGamma
            {
                GammaTitle = 2.2,
                NormalisedData = new List<double> {0,0.003,0.012,0.029,0.055,0.089,0.133,0.187,0.251,0.325,0.410,0.505,0.612,0.730,0.859,1,1.153,1.317,1.493}
            },
            new NormalisedGamma
            {
                GammaTitle = 2.4,
                NormalisedData = new List<double> {0,0.002,0.008,0.021,0.042,0.072,0.111,0.161,0.221,0.293,0.378,0.475,0.585,0.709,0.847,1,1.168,1.350,1.549}
            },
            new NormalisedGamma
            {
                GammaTitle = 2.6,
                NormalisedData = new List<double> {0,0.001,0.005,0.015,0.032,0.057,0.092,0.138,0.195,0.265,0.348,0.446,0.560,0.689,0.836,1,1.183,1.385,1.606}
            }
        };
    }
}
