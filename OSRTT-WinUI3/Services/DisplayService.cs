using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Management;
using OSRTT_WinUI3.Models;

namespace OSRTT_WinUI3.Services
{
    /// <summary>
    /// Service for detecting connected displays and their properties.
    /// Uses WMI to enumerate monitors since WindowsDisplayAPI is not available.
    /// </summary>
    public class DisplayService
    {
        public List<DisplayInfo> GetDisplays()
        {
            var displays = new List<DisplayInfo>();
            try
            {
                bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData)
                {
                    var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
                    if (GetMonitorInfo(hMonitor, ref info))
                    {
                        var bounds = info.rcMonitor;
                        displays.Add(new DisplayInfo
                        {
                            Name = info.szDevice,
                            Freq = GetDisplayFrequency(info.szDevice),
                            Resolution = $"{bounds.Right - bounds.Left}x{bounds.Bottom - bounds.Top}",
                            X = bounds.Left,
                            Y = bounds.Top,
                            Width = bounds.Right - bounds.Left,
                            Height = bounds.Bottom - bounds.Top,
                            IsPrimary = (info.dwFlags & 1) != 0
                        });
                    }

                    return true;
                }

                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, MonitorEnumProc, IntPtr.Zero);

                if (displays.Count == 0)
                {
                    displays.Add(new DisplayInfo
                    {
                        Name = "Primary Display",
                        Freq = 60,
                        Resolution = "1920x1080",
                        X = 0,
                        Y = 0,
                        Width = 1920,
                        Height = 1080,
                        IsPrimary = true
                    });
                }

                return displays;
            }
            catch
            {
                // Fallback: add a default entry
                displays.Add(new DisplayInfo
                {
                    Name = "Primary Display",
                    Freq = 60,
                    Resolution = "Unknown",
                    X = 0,
                    Y = 0,
                    Width = 1920,
                    Height = 1080,
                    IsPrimary = true
                });
            }

            if (displays.Count == 0)
            {
                displays.Add(new DisplayInfo
                {
                    Name = "Primary Display",
                    Freq = 60,
                    Resolution = "Unknown",
                    X = 0,
                    Y = 0,
                    Width = 1920,
                    Height = 1080,
                    IsPrimary = true
                });
            }

            return displays;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        private delegate bool MonitorEnumDelegate(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumDelegate lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DEVMODE
        {
            private const int CCHDEVICENAME = 32;
            private const int CCHFORMNAME = 32;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCHDEVICENAME)]
            public string dmDeviceName;
            public ushort dmSpecVersion;
            public ushort dmDriverVersion;
            public ushort dmSize;
            public ushort dmDriverExtra;
            public uint dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public uint dmDisplayOrientation;
            public uint dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCHFORMNAME)]
            public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel;
            public uint dmPelsWidth;
            public uint dmPelsHeight;
            public uint dmDisplayFlags;
            public uint dmDisplayFrequency;
            public uint dmICMMethod;
            public uint dmICMIntent;
            public uint dmMediaType;
            public uint dmDitherType;
            public uint dmReserved1;
            public uint dmReserved2;
            public uint dmPanningWidth;
            public uint dmPanningHeight;
        }

        private const int ENUM_CURRENT_SETTINGS = -1;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplaySettings(string? lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        private static int GetDisplayFrequency(string deviceName)
        {
            try
            {
                var mode = new DEVMODE
                {
                    dmSize = (ushort)Marshal.SizeOf<DEVMODE>()
                };
                if (EnumDisplaySettings(deviceName, ENUM_CURRENT_SETTINGS, ref mode) && mode.dmDisplayFrequency > 0)
                    return (int)mode.dmDisplayFrequency;
            }
            catch { }

            return 60;
        }

        /// <summary>
        /// Get the primary display refresh rate.
        /// </summary>
        public int GetPrimaryRefreshRate()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT * FROM Win32_VideoController");
                foreach (ManagementObject obj in searcher.Get())
                {
                    if (obj["CurrentRefreshRate"] != null)
                    {
                        return Convert.ToInt32(obj["CurrentRefreshRate"]);
                    }
                }
            }
            catch { }
            return 60;
        }
    }
}
