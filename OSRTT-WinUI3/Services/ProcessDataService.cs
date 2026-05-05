using System;
using System.Collections.Generic;
using System.Linq;
using MathNet.Numerics.Interpolation;
using OSRTT_WinUI3.Models;

namespace OSRTT_WinUI3.Services
{
    /// <summary>
    /// Processes raw OSRTT sensor captures into response-time metrics.
    ///
    /// This is the WinUI/MVVM-friendly replacement for the original WinForms
    /// ProcessData.cs business logic.  It intentionally contains no UI or
    /// WinForms Settings dependencies so it can be reused by Results, Heatmaps,
    /// and future charting pages.
    /// </summary>
    public class ProcessDataService
    {
        private readonly SettingsService _settingsService;

        private readonly List<VrrKey> _vrrTable = new()
        {
            new VrrKey { Name = "IRT", Type = 0, Best = 2, Middle = 14, Worst = 28 },
            new VrrKey { Name = "PRT", Type = 1, Best = 2, Middle = 8, Worst = 16 },
            new VrrKey { Name = "OS", Type = 2, Best = 5, Middle = 15, Worst = 25 }
        };

        public ProcessDataService(SettingsService settingsService)
        {
            _settingsService = settingsService;
        }

        // =========================================================================
        //  Public API
        // =========================================================================

        public List<List<ProcessedResult>> ProcessAllRuns(List<List<RawResultData>> data, RunSettings settings)
        {
            var processedRuns = new List<List<ProcessedResult>>();
            if (data.Count == 0) return processedRuns;

            // Build gamma table from raw data if available
            var gammaTable = settings.ExtraInfo == "gamma"
                ? new List<GammaResult>() // gamma will be populated externally
                : null;

            foreach (var run in data)
            {
                var processedRun = new List<ProcessedResult>();
                foreach (var raw in run)
                {
                    processedRun.Add(ProcessResponseTimeData(raw, settings, gammaTable));
                }
                processedRuns.Add(processedRun);
            }

            return processedRuns;
        }

        public List<ProcessedResult> ProcessAndAverage(
            List<List<RawResultData>> data,
            RunSettings settings,
            List<GammaResult>? gammaTable = null,
            int startDelay = 150)
        {
            var processedRuns = new List<List<ProcessedResult>>();
            foreach (var run in data)
            {
                var processedRun = new List<ProcessedResult>();
                foreach (var raw in run)
                {
                    processedRun.Add(ProcessResponseTimeData(raw, settings, gammaTable, startDelay));
                }
                processedRuns.Add(processedRun);
            }
            return AverageMultipleRuns(processedRuns, settings.OsMethod ?? CreateDefaultOsMethod());
        }

        // =========================================================================
        //  Response Time Processing (ported from ProcessData.ProcessResponseTimeData)
        // =========================================================================

        /// <summary>
        /// Process raw response time data for a single transition.
        /// Ported from old ProcessData.ProcessResponseTimeData with full gamma-corrected support,
        /// overshoot%, initial/perceived/complete three measurement types.
        /// </summary>
        public ProcessedResult ProcessResponseTimeData(
            RawResultData raw,
            RunSettings settings,
            List<GammaResult>? processedGamma = null,
            int startDelay = 150)
        {
            if (raw.Samples.Count < 20)
            {
                return CreateEmptyResult(raw);
            }

            int StartingRGB = raw.StartingRGB;
            int EndRGB = raw.EndRGB;
            int TimeTaken = raw.TimeTaken;
            int SampleCount = raw.SampleCount;
            int[] samples = raw.Samples.ToArray();
            double SampleTime = ((double)TimeTaken / (double)SampleCount);

            int[] originalSamples = new int[samples.Length];
            Array.Copy(samples, originalSamples, samples.Length);

            // Clean up flicker noise before filtering regular noise
            var culledSamples = CullBacklightFlicker(samples);
            Array.Copy(culledSamples.SampleArray, samples, culledSamples.SampleArray.Length);

            // Determine moving average period based on noise level. Original logic
            // only replaces raw gamma noise when flicker culling actually changed data.
            int noise = raw.NoiseLevel;
            if (culledSamples.NoiseLevel != 0)
            {
                noise = culledSamples.NoiseLevel;
            }
            int period = DetermineMovingAveragePeriod(noise, settings.MovingAverageSize);
            if (period > 1 && samples.Length > period + 20)
            {
                samples = SmoothData(samples, period);
            }

            if (samples.Length < 20)
            {
                return CreateEmptyResult(raw);
            }

            // Use simplified processing when no gamma table available
            if (processedGamma == null || processedGamma.Count == 0)
            {
                return ProcessResponseTimeDataSimple(raw, settings, samples, SampleTime, period);
            }

            // Full gamma-corrected processing
            return ProcessResponseTimeDataGammaCorrected(raw, settings, samples, SampleTime, period, processedGamma, startDelay);
        }

        /// <summary>
        /// Simplified processing without gamma correction (percentage-based thresholds).
        /// Used when no gamma table is available.
        /// </summary>
        private ProcessedResult ProcessResponseTimeDataSimple(RawResultData raw, RunSettings settings, int[] samples, double SampleTime, int period)
        {
            int baselineCount = Math.Clamp(samples.Length / 10, 10, 250);
            double startAverage = samples.Take(baselineCount).Average();
            double endAverage = samples.Skip(Math.Max(0, samples.Length - baselineCount)).Average();
            double measuredRange = endAverage - startAverage;

            int direction = measuredRange >= 0 ? 1 : -1;
            if (Math.Abs(measuredRange) < 1 && raw.StartingRGB != raw.EndRGB)
            {
                direction = raw.EndRGB > raw.StartingRGB ? 1 : -1;
                measuredRange = direction;
            }

            double absRange = Math.Max(1, Math.Abs(measuredRange));
            double startThreshold = startAverage + direction * absRange * 0.10;
            double initialEndThreshold = startAverage + direction * absRange * 0.50;
            double completeThreshold = startAverage + direction * absRange * 0.90;
            double settleThreshold = endAverage - direction * absRange * 0.05;

            int transitionStart = FindCrossing(samples, 0, samples.Length - 1, startThreshold, direction, forward: true);
            int initialEnd = FindCrossing(samples, transitionStart, samples.Length - 1, initialEndThreshold, direction, forward: true);
            int completeEnd = FindCrossing(samples, initialEnd, samples.Length - 1, completeThreshold, direction, forward: true);
            int perceivedEnd = FindLastSettled(samples, completeEnd, settleThreshold, direction);

            if (initialEnd < transitionStart) initialEnd = transitionStart;
            if (completeEnd < transitionStart) completeEnd = transitionStart;
            if (perceivedEnd < completeEnd) perceivedEnd = completeEnd;

            double overshootPercent = CalculateOvershootPercent(samples, endAverage, absRange, direction);
            double overshootRgb = CalculateOvershootRgb(overshootPercent, raw.StartingRGB, raw.EndRGB);

            double initialTime = Math.Round((initialEnd - transitionStart) * SampleTime / 1000.0, 1);
            double completeTime = Math.Round((completeEnd - transitionStart) * SampleTime / 1000.0, 1);
            double perceivedTime = Math.Round((perceivedEnd - transitionStart) * SampleTime / 1000.0, 1);
            double inputLag = Math.Round(transitionStart * SampleTime / 1000.0, 1);
            double vrr = CalculateVisualResponseRating(settings.RefreshRate, initialTime, perceivedTime, overshootRgb);

            return new ProcessedResult
            {
                StartingRGB = raw.StartingRGB,
                EndRGB = raw.EndRGB,
                SampleTime = SampleTime,
                InitTime = initialTime,
                InitStartIndex = transitionStart,
                InitEndIndex = initialEnd,
                PerTime = perceivedTime,
                PerStartIndex = transitionStart,
                PerEndIndex = perceivedEnd,
                CompTime = completeTime,
                CompStartIndex = transitionStart,
                CompEndIndex = completeEnd,
                Overshoot = Math.Round(overshootPercent, 1),
                OvershootRGB = Math.Round(overshootRgb, 1),
                VisualResponseRating = vrr,
                InputLag = inputLag,
                Offset = period
            };
        }

        /// <summary>
        /// Full gamma-corrected processing ported from old ProcessData.ProcessResponseTimeData.
        /// Finds transition start/end, calculates overshoot using gamma table,
        /// then measures initial/perceived/complete response times.
        /// </summary>
        private ProcessedResult ProcessResponseTimeDataGammaCorrected(
            RawResultData raw, RunSettings settings, int[] samples, double SampleTime, int period,
            List<GammaResult> processedGamma, int startDelay)
        {
            int StartingRGB = raw.StartingRGB;
            int EndRGB = raw.EndRGB;

            // Find max/min for overshoot detection
            int maxValue = samples.Max();
            int minValue = samples.Min();

            // Initialise transition boundaries
            int transStart = 0;
            int transEnd = 0;
            int initialTransStart = 0;
            int initialTransEnd = 0;
            int perceivedTransStart = 0;
            int perceivedTransEnd = 0;

            double overUnderRGB = 0.0;
            startDelay = Math.Clamp(startDelay, 1, samples.Length);

            // Build start baseline min/max
            int startMax = samples[5];
            int startMin = samples[5];
            int endMax = samples[samples.Length - 10];
            int endMin = samples[samples.Length - 10];

            for (int l = 0; l < Math.Min(startDelay, samples.Length); l++)
            {
                if (samples[l] < startMin) startMin = samples[l];
                else if (samples[l] > startMax) startMax = samples[l];
            }

            // Build end baseline min/max
            for (int m = samples.Length - 5; m > Math.Max(0, samples.Length - 300); m--)
            {
                if (samples[m] < endMin) endMin = samples[m];
                else if (samples[m] > endMax) endMax = samples[m];
            }

            // ---- Find transition start ----
            bool isRising = StartingRGB < EndRGB;
            for (int j = 0; j + 156 < samples.Length; j++)
            {
                if (isRising)
                {
                    if (samples[j] > startMax)
                    {
                        int checkOffset = StartingRGB == 0 && EndRGB == 26 ? 25 : 50;
                        int checkOffset2 = StartingRGB == 0 && EndRGB == 26 ? 75 : 100;
                        int checkOffset3 = StartingRGB == 0 && EndRGB == 26 ? 100 : 100;
                        if ((samples[j + 50] > (samples[j] + checkOffset) || samples[j + 56] > (samples[j] + checkOffset))
                            && (samples[j + 100] > (samples[j] + checkOffset2) || samples[j + 106] > (samples[j] + checkOffset2))
                            && (samples[j + 125] > (samples[j] + checkOffset2) || samples[j + 131] > (samples[j] + checkOffset2))
                            && (samples[j + 150] > (samples[j] + checkOffset3) || samples[j + 156] > (samples[j] + checkOffset3)))
                        {
                            transStart = j;
                            break;
                        }
                        else if (samples[j] > startMax)
                        {
                            startMax = samples[j];
                        }
                    }
                }
                else
                {
                    if (samples[j] < startMin)
                    {
                        int checkOffset = StartingRGB == 26 && EndRGB == 0 ? 25 : 50;
                        int checkOffset2 = StartingRGB == 26 && EndRGB == 0 ? 75 : 100;
                        int checkOffset3 = StartingRGB == 26 && EndRGB == 0 ? 100 : 100;
                        if ((samples[j + 50] < (samples[j] - checkOffset) || samples[j + 56] < (samples[j] - checkOffset))
                            && (samples[j + 100] < (samples[j] - checkOffset2) || samples[j + 106] < (samples[j] - checkOffset2))
                            && (samples[j + 125] < (samples[j] - checkOffset2) || samples[j + 131] < (samples[j] - checkOffset2))
                            && (samples[j + 150] < (samples[j] - checkOffset3) || samples[j + 156] < (samples[j] - checkOffset3)))
                        {
                            transStart = j;
                            break;
                        }
                        else if (samples[j] < startMin)
                        {
                            startMin = samples[j];
                        }
                    }
                }
            }

            // ---- Find transition end (from the end) ----
            for (int j = samples.Length - 1; j - 156 >= 0; j--)
            {
                if (isRising)
                {
                    if (maxValue > (endMax + 100)) // Overshoot case
                    {
                        if (samples[j] > endMax)
                        {
                            if (samples[j - 100] > (samples[j] + 50) && samples[j - 125] > (samples[j] + 50))
                            { transEnd = j; break; }
                            else if (samples[j] > endMax)
                            {
                                endMax = samples[j];
                            }
                        }
                    }
                    else
                    {
                        if (samples[j] <= (endMin + 20))
                        {
                            int checkOffset = StartingRGB == 0 && EndRGB == 26 ? 25 : 50;
                            if ((samples[j - 100] < (samples[j] - checkOffset) || samples[j - 106] < (samples[j] - checkOffset))
                                && (samples[j - 125] < (samples[j] - checkOffset * 1.5) || samples[j - 131] < (samples[j] - checkOffset * 1.5))
                                && (samples[j - 150] < (samples[j] - checkOffset * 2) || samples[j - 156] < (samples[j] - checkOffset * 2)))
                            { transEnd = j; break; }
                            else if (samples[j] < endMin)
                            {
                                endMin = samples[j];
                            }
                        }
                    }
                }
                else
                {
                    if (minValue < (endMin - 100)) // Undershoot case
                    {
                        if (samples[j] < endMin)
                        {
                            if (samples[j - 100] < (samples[j] - 50) && samples[j - 125] < (samples[j] - 50))
                            { transEnd = j; break; }
                            else if (samples[j] < endMin) endMin = samples[j];
                        }
                    }
                    else
                    {
                        if (samples[j] > endMax)
                        {
                            int checkOffset = StartingRGB == 26 && EndRGB == 0 ? 25 : 50;
                            if ((samples[j - 100] > (samples[j] + checkOffset) || samples[j - 106] > (samples[j] + checkOffset))
                                && (samples[j - 125] > (samples[j] + checkOffset * 1.5) || samples[j - 131] > (samples[j] + checkOffset * 1.5))
                                && (samples[j - 150] > (samples[j] + checkOffset * 2) || samples[j - 156] > (samples[j] + checkOffset * 2)))
                            { transEnd = j; break; }
                            else if (samples[j] > endMax)
                            {
                                endMax = samples[j];
                            }
                        }
                    }
                }
            }

            if (transEnd <= transStart)
            {
                transEnd = samples.Length - 1;
            }

            // ---- Compute start/end averages ----
            double startAverage = 0, endAverage = 0;
            int avgStart = Math.Max(1, transStart - 200);
            int avgEnd = Math.Min(samples.Length, transEnd + 400);
            if (transStart < 200) avgStart = Math.Max(1, transStart - transStart / 5);
            if ((samples.Length - transEnd) < 400) avgEnd = Math.Min(samples.Length, transEnd + (samples.Length - transEnd) / 5);

            for (int q = 0; q < avgStart; q++) startAverage += samples[q];
            startAverage /= avgStart;
            startAverage = Math.Round(startAverage, 0);

            for (int q = avgEnd; q < samples.Length; q++) endAverage += samples[q];
            endAverage /= (samples.Length - avgEnd);
            endAverage = Math.Round(endAverage, 0);

            // Get transition window min/max
            int arrSize = transEnd - transStart + 100;
            if (samples.Length < (transEnd + 100))
            {
                arrSize = samples.Length - transStart;
            }
            if (arrSize < 110)
            {
                arrSize = 200;
            }
            if ((transEnd - transStart) != 0)
            {
                int[] transitionSamples = new int[arrSize];
                Array.Copy(samples, transStart, transitionSamples, 0, arrSize);
                maxValue = transitionSamples.Max();
                minValue = transitionSamples.Min();
            }

            // ---- Overshoot calculations using gamma table ----
            double overshootPercent = 0;
            double overshootRGBDiff = 0;
            double peakValue = isRising ? maxValue : minValue;

            if (isRising)
            {
                if (maxValue > (endAverage + 100) && maxValue > (processedGamma[Math.Min(EndRGB, processedGamma.Count - 1)].LightLevel + 100))
                {
                    overUnderRGB = ConvertLightToRgb(maxValue, processedGamma);
                    if (overUnderRGB >= 0)
                    {
                        overshootRGBDiff = overUnderRGB - EndRGB;
                        OsMethods osMethod = settings.OsMethod ?? CreateDefaultOsMethod();
                        double os;
                        if (osMethod.EndPercent)
                        {
                            os = (overUnderRGB - EndRGB) / EndRGB;
                        }
                        else
                        {
                            os = overshootRGBDiff / (EndRGB - StartingRGB);
                        }
                        overshootPercent = Math.Round(os * 100, 1);
                    }
                }
            }
            else
            {
                if (minValue < (endAverage - 100) && minValue < (processedGamma[Math.Min(EndRGB, processedGamma.Count - 1)].LightLevel - 100))
                {
                    overUnderRGB = ConvertLightToRgb(minValue, processedGamma);
                    if (overUnderRGB >= 0)
                    {
                        overshootRGBDiff = EndRGB - overUnderRGB;
                        OsMethods osMethod = settings.OsMethod ?? CreateDefaultOsMethod();
                        double os;
                        if (osMethod.EndPercent)
                        {
                            os = (EndRGB - overUnderRGB) / EndRGB;
                        }
                        else
                        {
                            os = overshootRGBDiff / (StartingRGB - EndRGB);
                        }
                        overshootPercent = Math.Round(os * 100, 1);
                        if (overshootPercent < 1) overshootPercent = 0;
                    }
                }
            }

            // ---- Initial and Perceived response time measurements ----
            RtMethods rtMethod = settings.RtMethod ?? CreateDefaultRtMethod();
            double RGBTolerance = rtMethod.Tolerance;
            double tol = (RGBTolerance / 100.0);
            int tol1 = 25, tol2 = 50, tol3 = 75;

            double start3, end3, endPer3 = 0;
            double endOffsetRGB = 0;

            if (isRising)
            {
                if (!rtMethod.GammaCorrected)
                {
                    double range3 = (endAverage - startAverage) * tol;
                    start3 = startAverage + range3;
                    end3 = endAverage - range3;
                    endPer3 = peakValue > (endAverage + range3) ? endAverage + range3 : endAverage - range3;
                }
                else
                {
                    if (rtMethod.Percentage)
                    {
                        RGBTolerance = (EndRGB - StartingRGB) * tol;
                        RGBTolerance = Math.Round(RGBTolerance, 0);
                    }
                    endOffsetRGB = EndRGB - RGBTolerance;
                    start3 = processedGamma[Convert.ToInt32(StartingRGB + RGBTolerance)].LightLevel;
                    end3 = processedGamma[Convert.ToInt32(EndRGB - RGBTolerance)].LightLevel;
                    if (overUnderRGB > (EndRGB + RGBTolerance) && overUnderRGB != 0)
                        endOffsetRGB = EndRGB + RGBTolerance;
                    else if (overUnderRGB < 0)
                        endOffsetRGB = EndRGB;
                    endPer3 = processedGamma[Convert.ToInt32(endOffsetRGB)].LightLevel;
                    if (overUnderRGB < 0)
                    {
                        endPer3 *= 1.02;
                    }
                }
                if (endPer3 >= 65520)
                {
                    endPer3 = 65500;
                }

                // Find initial start point
                for (int j = (transStart - 20); j < (transEnd + 20); j++)
                {
                    if (samples[j] >= start3 && initialTransStart == 0)
                    {
                        if ((samples[j + 50] > (start3 + tol1) || samples[j + 60] > (start3 + tol1))
                            && (samples[j + 100] > (start3 + tol2) || samples[j + 110] > (start3 + tol2))
                            && (samples[j + 150] > (start3 + tol3) || samples[j + 160] > (start3 + tol3)))
                        {
                            initialTransStart = j;
                            perceivedTransStart = j;
                        }
                        else if (j == transEnd)
                        {
                            initialTransStart = transStart;
                            perceivedTransStart = transStart;
                        }
                    }
                    else if (samples[j] >= end3)
                    {
                            if ((samples[j + 20] > (end3 + tol1) || samples[j + 25] > (end3 + tol1))
                                && (samples[j + 30] > (end3 + tol2) || samples[j + 35] > (end3 + tol2))
                                && (samples[j + 50] > (end3 + tol3) || samples[j + 55] > (end3 + tol3)))
                            {
                                initialTransEnd = j;
                                break;
                            }
                        }
                    if (j == transEnd)
                    {
                        initialTransEnd = transEnd;
                        break;
                    }
                }

                // Find perceived end point (search backwards)
                for (int j = (transEnd + 20); j > (transStart - 20); j--)
                {
                    if (endOffsetRGB > EndRGB || overUnderRGB < 0 || (endOffsetRGB == 0 && endPer3 > endAverage && overshootPercent > 1))
                    {
                        if (samples[j] >= endPer3)
                        {
                            if ((samples[j - 25] > (endPer3 + tol1) || samples[j - 30] > (endPer3 + tol1))
                                && (samples[j - 35] > (endPer3 + tol2) || samples[j - 40] > (endPer3 + tol2)))
                            { perceivedTransEnd = j; break; }
                        }
                    }
                    else
                    {
                        if (samples[j] <= endPer3)
                        {
                            if ((samples[j - 50] < (endPer3 - tol1) || samples[j - 60] < (endPer3 - tol1))
                                && (samples[j - 100] < (endPer3 - tol2) || samples[j - 110] < (endPer3 - tol2))
                                && (samples[j - 150] < (endPer3 - tol3) || samples[j - 160] < (endPer3 - tol3)))
                            { perceivedTransEnd = j; break; }
                        }
                    }
                    if (j == transStart)
                    {
                        perceivedTransEnd = transStart;
                        break;
                    }
                }
            }
            else
            {
                // Dark transition (light -> dark)
                if (!rtMethod.GammaCorrected)
                {
                    double range3 = (startAverage - endAverage) * tol;
                    start3 = startAverage - range3;
                    end3 = endAverage + range3;
                    endPer3 = peakValue < (endAverage - range3) ? endAverage - range3 : endAverage + range3;
                }
                else
                {
                    if (rtMethod.Percentage)
                    {
                        RGBTolerance = (StartingRGB - EndRGB) * tol;
                        RGBTolerance = Math.Round(RGBTolerance, 0);
                    }
                    endOffsetRGB = EndRGB + RGBTolerance;
                    start3 = processedGamma[Convert.ToInt32(StartingRGB - RGBTolerance)].LightLevel;
                    end3 = processedGamma[Convert.ToInt32(EndRGB + RGBTolerance)].LightLevel;
                    if (overUnderRGB < (EndRGB - RGBTolerance) && overUnderRGB != 0)
                        endOffsetRGB = EndRGB - RGBTolerance;
                    endPer3 = processedGamma[Convert.ToInt32(endOffsetRGB)].LightLevel;
                }

                int endTol1 = tol1;
                int endTol2 = tol2;
                int endTol3 = tol3;
                if (end3 < samples.Min() * 1.2)
                {
                    endTol1 = (int)((end3 - samples.Min()) * 0.1);
                    endTol2 = (int)((end3 - samples.Min()) * 0.2);
                    endTol3 = (int)((end3 - samples.Min()) * 0.3);
                }

                // Find initial start point
                for (int j = Math.Max(0, transStart - 20); j < Math.Min(samples.Length, transEnd + 20); j++)
                {
                    if (samples[j] <= start3 && initialTransStart == 0)
                    {
                        if ((samples[j + 50] < (start3 - tol1) || samples[j + 60] < (start3 - tol1))
                            && (samples[j + 100] < (start3 - tol2) || samples[j + 110] < (start3 - tol2))
                            && (samples[j + 150] < (start3 - tol3) || samples[j + 160] < (start3 - tol3)))
                        {
                            initialTransStart = j;
                            perceivedTransStart = j;
                        }
                        else if (j == transEnd)
                        {
                            initialTransStart = transStart;
                            perceivedTransStart = transStart;
                        }
                    }
                    else if (samples[j] <= end3)
                    {
                        if ((samples[j + 50] < (end3 - endTol1) || samples[j + 60] < (end3 - endTol1))
                            && (samples[j + 100] < (end3 - endTol2) || samples[j + 110] < (end3 - endTol2))
                            && (samples[j + 150] < (end3 - endTol3) || samples[j + 160] < (end3 - endTol3)))
                        {
                            initialTransEnd = j;
                            break;
                        }
                    }
                    if (j == transEnd)
                    {
                        initialTransEnd = transEnd;
                        break;
                    }
                }

                // Find perceived end point
                for (int j = (transEnd + 20); j > (transStart - 20); j--)
                {
                    if ((endOffsetRGB < EndRGB && endOffsetRGB != 0) || (endPer3 < endAverage && endOffsetRGB == 0 && overshootPercent > 1))
                    {
                        if (samples[j] <= endPer3)
                        {
                            if ((samples[j - 20] < (endPer3 - endTol1) || samples[j - 25] < (endPer3 - endTol1))
                                && (samples[j - 30] < (endPer3 - endTol2) || samples[j - 35] < (endPer3 - endTol2)))
                            { perceivedTransEnd = j; break; }
                        }
                    }
                    else
                    {
                        if (samples[j] >= endPer3)
                        {
                            if ((samples[j - 50] > (endPer3 + tol1) || samples[j - 60] > (endPer3 + tol1))
                                && (samples[j - 100] > (endPer3 + tol2) || samples[j - 110] > (endPer3 + tol2))
                                && (samples[j - 150] > (endPer3 + tol3) || samples[j - 160] > (endPer3 + tol3)))
                            { perceivedTransEnd = j; break; }
                        }
                    }
                    if (j == transStart)
                    {
                        perceivedTransEnd = transStart;
                        break;
                    }
                }
            }

            // Ensure perceived >= initial
            if (perceivedTransEnd < initialTransEnd) perceivedTransEnd = initialTransEnd;

            // ---- Compute final times ----
            double transTime = ((transEnd - transStart) * SampleTime) / 1000;
            double initialTransTime = ((initialTransEnd - initialTransStart) * SampleTime) / 1000;
            double perceivedTransTime = ((perceivedTransEnd - perceivedTransStart) * SampleTime) / 1000;
            double inputLagTime = (transStart * SampleTime) / 1000;

            double responseTime = Math.Round(transTime, 1);
            double initialResponseTime = Math.Round(initialTransTime, 1);
            double perceivedResponseTime = Math.Round(perceivedTransTime, 1);
            double inputLag = Math.Round(inputLagTime, 1);

            // VRR rating
            double vrr = CalculateVisualResponseRating(settings.RefreshRate, initialResponseTime, perceivedResponseTime, overshootRGBDiff);

            // Determine overshoot output based on method
            OsMethods osMethod2 = settings.OsMethod ?? CreateDefaultOsMethod();
            double finalOvershoot;
            if (osMethod2.GammaCorrected && !osMethod2.EndPercent && !osMethod2.RangePercent)
            {
                finalOvershoot = overshootRGBDiff;
                if (overUnderRGB < 0) finalOvershoot = 100;
            }
            else if (osMethod2.EndPercent || osMethod2.RangePercent)
            {
                finalOvershoot = overshootPercent;
            }
            else
            {
                finalOvershoot = overshootPercent;
            }

            return new ProcessedResult
            {
                StartingRGB = StartingRGB,
                EndRGB = EndRGB,
                SampleTime = SampleTime,
                InitTime = initialResponseTime,
                InitStartIndex = initialTransStart,
                InitEndIndex = initialTransEnd,
                PerTime = perceivedResponseTime,
                PerStartIndex = perceivedTransStart,
                PerEndIndex = perceivedTransEnd,
                CompTime = responseTime,
                CompStartIndex = transStart,
                CompEndIndex = transEnd,
                Overshoot = finalOvershoot,
                OvershootRGB = overshootRGBDiff,
                VisualResponseRating = vrr,
                InputLag = inputLag,
                Offset = period
            };
        }

        // =========================================================================
        //  Gamma Table Processing (ported from ProcessData.processGammaTable)
        // =========================================================================

        /// <summary>
        /// Process raw gamma measurements into a full gamma lookup table.
        /// Ported from ProcessData.processGammaTable.
        /// </summary>
        public List<GammaResult>? ProcessGammaTable(List<int[]> gamma, List<RawResultData> rawData)
        {
            if (gamma.Count == 0) return null;

            double[] rgbVals = new double[gamma.Count + 3];
            double[] lightLevelVals = new double[gamma.Count + 3];

            for (int i = 0; i < gamma.Count; i++)
            {
                int[] dataLine = gamma[i].Skip(300).ToArray();
                if (dataLine.Length <= 100) return null;
                int lineAverage = 0;
                for (int j = 0; j < dataLine.Length - 100; j++)
                {
                    lineAverage += dataLine[j];
                }
                foreach (var result in rawData)
                {
                    if (result.StartingRGB == gamma[i][0])
                    {
                        result.NoiseLevel = dataLine.Max() - dataLine.Min();
                    }
                }
                lineAverage /= (dataLine.Length - 100);
                rgbVals[i] = gamma[i][0];
                lightLevelVals[i] = lineAverage;
            }

            // Extrapolate upwards to catch overshoot above RGB 255
            double[] normalRGB = new double[rgbVals.Length];
            double[] normalLight = new double[lightLevelVals.Length];
            double peakLight = lightLevelVals[gamma.Count - 1];
            if (peakLight <= 0) return null;

            for (int i = 0; i < normalLight.Length - 3; i++)
            {
                normalRGB[i] = 17.0 * i / 255.0;
                normalLight[i] = lightLevelVals[i] / peakLight;
            }

            // Find closest matching gamma curve from standard table
            List<double> closestMatchGamma = GammaTable.NormalGamma[0].NormalisedData;
            double gammaDifference = 100;
            foreach (var g in GammaTable.NormalGamma)
            {
                double diff = 0;
                for (int a = 0; a < normalLight.Length && a < g.NormalisedData.Count; a++)
                {
                    double big = normalLight[a];
                    double little = g.NormalisedData[a];
                    if (big < little) { little = normalLight[a]; big = g.NormalisedData[a]; }
                    diff += big - little;
                }
                if (diff < gammaDifference)
                {
                    gammaDifference = diff;
                    closestMatchGamma = g.NormalisedData;
                }
            }

            // Extrapolate remaining points
            for (int k = gamma.Count; k < normalLight.Length; k++)
            {
                double val = closestMatchGamma[k] * peakLight;
                rgbVals[k] = 17 * k;
                lightLevelVals[k] = Math.Round(val, 0);
            }

            // Interpolate using PCHIP spline (MathNet.Numerics)
            IInterpolation spline = CubicSpline.InterpolatePchipSorted(rgbVals, lightLevelVals);

            List<GammaResult> gammaResults = new();
            for (int k = 0; k < 307; k++)
            {
                gammaResults.Add(new GammaResult
                {
                    RGB = k,
                    LightLevel = (int)Math.Round(spline.Interpolate(k))
                });
            }
            return gammaResults;
        }

        // =========================================================================
        //  Test Latency Processing (ported from ProcessData.processTestLatency)
        // =========================================================================

        /// <summary>
        /// Process test latency data to find the start delay.
        /// Ported from ProcessData.processTestLatency.
        /// </summary>
        public int ProcessTestLatency(List<int> testLatency)
        {
            int startDelay = 150;
            if (testLatency.Count == 0) return startDelay;

            int[] tl = testLatency.Skip(5).ToArray();
            for (int n = 0; n < tl.Length; n++)
            {
                if (tl[n] > 8000)
                {
                    if (n <= 150 && n > 30)
                        startDelay = n - 30;
                    else if (n < 30)
                        startDelay = n / 2;
                    else if (n > 400)
                        startDelay = 250;
                    break;
                }
            }
            return startDelay;
        }

        // =========================================================================
        //  ABL Detection (ported from ProcessData.checkForABL)
        // =========================================================================

        /// <summary>
        /// Check for Automatic Brightness Limiter (ABL) in OLED displays.
        /// </summary>
        public bool CheckForABL(List<List<RawResultData>> rawResults, List<List<ProcessedResult>> processedResults)
        {
            if (rawResults.Count == 0 || processedResults.Count == 0) return false;

            foreach (var item in rawResults[0])
            {
                if (item.StartingRGB != 0 || item.EndRGB <= 203) continue;

                foreach (var processed in processedResults[0])
                {
                    if (processed.StartingRGB != 0 || processed.EndRGB != item.EndRGB) continue;
                    if (processed.InitTime >= 2) continue;

                    try
                    {
                        int[] smoothed = SmoothData(item.Samples.ToArray(), processed.Offset);
                        int numOfSamples = 250;
                        int startAvg = 0, midAvg = 0, endAvg = 0;
                        int delta = 1000;

                        for (int i = processed.InitEndIndex; i < Math.Min(smoothed.Length, processed.InitEndIndex + numOfSamples); i++)
                            startAvg += smoothed[i];

                        int midPoint = (smoothed.Length - processed.InitEndIndex) / 2;
                        if (midPoint + numOfSamples < smoothed.Length - 1)
                        {
                            for (int i = midPoint; i < midPoint + numOfSamples; i++)
                                midAvg += smoothed[i];
                        }
                        else midAvg = endAvg;

                        for (int i = smoothed.Length - 1; i > Math.Max(0, smoothed.Length - numOfSamples); i--)
                            endAvg += smoothed[i];

                        startAvg /= numOfSamples;
                        midAvg /= numOfSamples;
                        endAvg /= numOfSamples;

                        if ((startAvg - endAvg) > delta && (midAvg - endAvg) > (delta / 2))
                            return true;
                    }
                    catch { }
                }
            }
            return false;
        }

        // =========================================================================
        //  Averaging (enhanced with outlier rejection)
        // =========================================================================

        public List<ProcessedResult> AverageMultipleRuns(List<List<ProcessedResult>> multipleRunData, OsMethods osMethod)
        {
            if (multipleRunData.Count == 0 || multipleRunData[0].Count == 0) return new List<ProcessedResult>();

            int resultCount = multipleRunData[0].Count;
            List<ProcessedResult> averageData = new();

            for (int k = 0; k < resultCount; k++)
            {
                ProcessedResult res = new();
                List<double> rTLine = new();
                List<double> initRTLine = new();
                List<double> perRTLine = new();
                List<double> oSLine = new();
                List<double> vrrLine = new();
                List<double> iLLine = new();

                foreach (var list in multipleRunData)
                {
                    rTLine.Add(list[k].CompTime);
                    initRTLine.Add(list[k].InitTime);
                    perRTLine.Add(list[k].PerTime);
                    oSLine.Add(list[k].Overshoot);
                    vrrLine.Add(list[k].VisualResponseRating);
                    iLLine.Add(list[k].InputLag);
                }

                double rtMedian = GetMedian(rTLine.ToArray());
                double initRtMedian = GetMedian(initRTLine.ToArray());
                double perRtMedian = GetMedian(perRTLine.ToArray());
                double osMedian = GetMedian(oSLine.ToArray());
                double vrrMedian = GetMedian(vrrLine.ToArray());
                double ilMedian = GetMedian(iLLine.ToArray());
                int validTimeResults = 0;
                int validInitialTimeResults = 0;
                int validPerceivedTimeResults = 0;
                int validOvershootResults = 0;
                int validVRRResults = 0;
                int validILResults = 0;

                foreach (var o in multipleRunData)
                {
                    if ((o[k].CompTime < (rtMedian * 1.2) && o[k].CompTime > (rtMedian * 0.8)) || multipleRunData.Count < 3)
                    {
                        res.CompTime += o[k].CompTime;
                        validTimeResults++;
                    }
                    if ((o[k].InitTime < (initRtMedian * 1.2) && o[k].InitTime > (initRtMedian * 0.8)) || multipleRunData.Count < 3)
                    {
                        res.InitTime += o[k].InitTime;
                        validInitialTimeResults++;
                    }
                    if ((o[k].PerTime < (perRtMedian * 1.2) && o[k].PerTime > (perRtMedian * 0.8)) || multipleRunData.Count < 3)
                    {
                        res.PerTime += o[k].PerTime;
                        validPerceivedTimeResults++;
                    }
                    if ((o[k].Overshoot < (osMedian * 1.2) && o[k].Overshoot > (osMedian * 0.8) && o[k].Overshoot != 0) || multipleRunData.Count < 3)
                    {
                        res.Overshoot += o[k].Overshoot;
                        validOvershootResults++;
                    }
                    if ((o[k].VisualResponseRating < (vrrMedian * 1.2) && o[k].VisualResponseRating > (vrrMedian * 0.8)) || multipleRunData.Count < 3)
                    {
                        res.VisualResponseRating += o[k].VisualResponseRating;
                        validVRRResults++;
                    }
                    if ((o[k].InputLag < (ilMedian * 1.2) && o[k].InputLag > (ilMedian * 0.8)) || multipleRunData.Count < 3)
                    {
                        res.InputLag += o[k].InputLag;
                        validILResults++;
                    }
                }

                res.StartingRGB = multipleRunData[0][k].StartingRGB;
                res.EndRGB = multipleRunData[0][k].EndRGB;
                res.CompTime = Math.Round(res.CompTime / validTimeResults, 1);
                res.InitTime = Math.Round(res.InitTime / validInitialTimeResults, 1);
                res.PerTime = Math.Round(res.PerTime / validPerceivedTimeResults, 1);

                if (res.Overshoot != 0)
                {
                    res.Overshoot = res.Overshoot / validOvershootResults;
                    if (osMethod.GammaCorrected && (!osMethod.EndPercent || !osMethod.RangePercent))
                        res.Overshoot = Math.Round(res.Overshoot, 0);
                    else
                        res.Overshoot = Math.Round(res.Overshoot, 1);
                }

                res.VisualResponseRating = Math.Round(res.VisualResponseRating / validVRRResults, 1);
                res.InputLag = Math.Round(res.InputLag / validILResults, 1);
                averageData.Add(res);
            }

            return averageData;
        }

        // =========================================================================
        //  Utility Methods
        // =========================================================================

        public int[] SmoothData(int[] samples, int period)
        {
            if (period <= 1 || samples.Length <= period) return samples.ToArray();

            int[] buffer = new int[period];
            int[] averagedSamples = new int[samples.Length];
            int currentIndex = 0;
            for (int a = 0; a < samples.Length; a++)
            {
                buffer[currentIndex] = samples[a] / period;
                int movAvg = 0;
                for (int b = 0; b < period; b++)
                {
                    movAvg += buffer[b];
                }
                averagedSamples[a] = movAvg;
                currentIndex = (currentIndex + 1) % period;
            }
            return averagedSamples.Skip(period).ToArray();
        }

        public CulledSamples CullBacklightFlicker(int[] samplesIn)
        {
            int[] samples = samplesIn.ToArray();
            if (!_settingsService.Settings.FlickerCulling || samples.Length < 20)
            {
                return new CulledSamples { SampleArray = samples, NoiseLevel = 0 };
            }

            var flickerLocations = new SortedSet<int>();
            const int lookBehind = 3;
            const int lookAhead = 100;

            for (int i = lookBehind; i < samples.Length; i++)
            {
                if (samples[i] >= samples[i - lookBehind] * 0.5) continue;

                var potential = new List<int> { i - 2, i - 1, i };
                for (int k = i + 1; k < Math.Min(samples.Length, i + lookAhead); k++)
                {
                    if (samples[k] < samples[i] || samples[k] < samples[i] * 1.1 || samples[k] < samples[i - lookBehind] * 0.5)
                    {
                        potential.Add(k);
                    }
                    else if (samples[k] > samples[i - lookBehind] * 0.9)
                    {
                        int last = potential.Last();
                        foreach (int p in potential.Concat(Enumerable.Range(last + 1, 5)))
                        {
                            if (p > 0 && p < samples.Length - 1) flickerLocations.Add(p);
                        }
                        i = k + 5;
                        break;
                    }
                }
            }

            foreach (var group in GroupContinuous(flickerLocations))
            {
                int start = group.First();
                int end = group.Last();
                if (start <= 0 || end >= samples.Length - 1) continue;

                double before = samples[start - 1];
                double after = samples[end + 1];
                int length = end - start + 1;
                for (int j = 0; j < length; j++)
                {
                    double t = (j + 1.0) / (length + 1.0);
                    samples[start + j] = (int)Math.Round(before + (after - before) * t);
                }
            }

            if (flickerLocations.Count == 0)
            {
                return new CulledSamples { SampleArray = samples, NoiseLevel = 0 };
            }

            int max = 0;
            int min = 65536;
            for (int i = 20; i < Math.Min(300, samples.Length); i++)
            {
                if (samples[i] < min) min = samples[i];
                else if (samples[i] > max) max = samples[i];
            }

            return new CulledSamples { SampleArray = samples, NoiseLevel = max - min };
        }

        public RtMethods CreateDefaultRtMethod() => new()
        {
            Type = "standard",
            Name = "RGB 10 Tolerance",
            Tolerance = 10,
            GammaCorrected = true,
            Percentage = false
        };

        public OsMethods CreateDefaultOsMethod() => new()
        {
            Type = "rgb",
            Name = "RGB Values",
            EndPercent = false,
            RangePercent = false,
            GammaCorrected = true
        };

        // =========================================================================
        //  Private Helpers
        // =========================================================================

        private static double ConvertLightToRgb(double lightLevel, List<GammaResult> gammaTable)
        {
            for (int i = 0; i < gammaTable.Count; i++)
            {
                if (lightLevel <= gammaTable[i].LightLevel)
                {
                    if (i == 0) return 0;
                    int diff1 = gammaTable[i].LightLevel - (int)lightLevel;
                    int diff2 = (int)lightLevel - gammaTable[i - 1].LightLevel;
                    return diff1 < diff2 ? gammaTable[i].RGB : gammaTable[i - 1].RGB;
                }
            }
            // Light level exceeds table
            return lightLevel > 65500 ? 261 : 256;
        }

        private int DetermineMovingAveragePeriod(int noiseLevel, int configuredMinimum)
        {
            int period = noiseLevel switch
            {
                < 250 => 20,
                < 500 => 30,
                < 750 => 40,
                _ => 50
            };
            return Math.Max(period, Math.Max(1, configuredMinimum));
        }

        private static double GetSampleTimeMs(RawResultData raw)
        {
            double sampleTime = raw.SampleTime;
            if (sampleTime <= 0 && raw.TimeTaken > 0 && raw.SampleCount > 0)
                sampleTime = (double)raw.TimeTaken / raw.SampleCount;
            if (sampleTime > 20) sampleTime /= 1000.0;
            return Math.Max(sampleTime, 0.001);
        }

        private static int FindCrossing(int[] samples, int start, int end, double threshold, int direction, bool forward)
        {
            start = Math.Clamp(start, 0, samples.Length - 1);
            end = Math.Clamp(end, 0, samples.Length - 1);
            if (forward)
            {
                for (int i = start; i <= end; i++)
                    if ((direction > 0 && samples[i] >= threshold) || (direction < 0 && samples[i] <= threshold))
                        return i;
                return end;
            }
            for (int i = end; i >= start; i--)
                if ((direction > 0 && samples[i] >= threshold) || (direction < 0 && samples[i] <= threshold))
                    return i;
            return start;
        }

        private static int FindLastSettled(int[] samples, int start, double threshold, int direction)
        {
            start = Math.Clamp(start, 0, samples.Length - 1);
            for (int i = samples.Length - 1; i >= start; i--)
            {
                if ((direction > 0 && samples[i] < threshold) || (direction < 0 && samples[i] > threshold))
                    return Math.Min(samples.Length - 1, i + 1);
            }
            return start;
        }

        private static double CalculateOvershootPercent(int[] samples, double endAverage, double absRange, int direction)
        {
            double peak = direction > 0 ? samples.Max() : samples.Min();
            double overshoot = direction > 0 ? peak - endAverage : endAverage - peak;
            if (overshoot <= 0) return 0;
            return Math.Max(0, overshoot / absRange * 100.0);
        }

        private static double CalculateOvershootRgb(double overshootPercent, int startRgb, int endRgb)
        {
            double rgbRange = Math.Max(1, Math.Abs(endRgb - startRgb));
            return rgbRange * overshootPercent / 100.0;
        }

        private double CalculateVisualResponseRating(int refreshRate, double initialResponseTime, double perceivedResponseTime, double overshootRgb)
        {
            double frameTimeScore = refreshRate > 0 ? (10 - (1000.0 / refreshRate)) * 10 : 0;
            frameTimeScore = Math.Clamp(frameTimeScore, 0, 100);

            double initialScore = 0, perceivedScore = 0, overshootScore = 0;

            foreach (var key in _vrrTable)
            {
                double value = key.Type switch
                {
                    0 => initialResponseTime,
                    1 => Math.Max(0, perceivedResponseTime - initialResponseTime),
                    2 => overshootRgb,
                    _ => 0
                };
                double score = ScoreAgainstKey(value, key);
                if (key.Type == 0) initialScore = score;
                if (key.Type == 1) perceivedScore = score;
                if (key.Type == 2) overshootScore = score;
            }

            double vrr = frameTimeScore * 0.1 + overshootScore * 0.1 + perceivedScore * 0.3 + initialScore * 0.5;
            return Math.Round(Math.Clamp(vrr, 0, 100), 1);
        }

        private static double ScoreAgainstKey(double value, VrrKey key)
        {
            if (value <= key.Best) return 100;
            if (value >= key.Worst) return 0;
            double distanceToWorst = (value - key.Best) / (key.Worst - key.Best);
            return Math.Clamp((1 - distanceToWorst) * 100, 0, 100);
        }

        private static double GetMedian(IReadOnlyCollection<double> source)
        {
            double[] sorted = source.ToArray();
            Array.Sort(sorted);
            int mid = sorted.Length / 2;
            return sorted.Length % 2 != 0 ? sorted[mid] : (sorted[mid] + sorted[mid - 1]) / 2.0;
        }

        private static int EstimateNoise(int[] samples)
        {
            if (samples.Length == 0) return 0;
            int count = Math.Min(samples.Length, 300);
            int start = Math.Min(20, Math.Max(0, samples.Length - count));
            var window = samples.Skip(start).Take(count).ToArray();
            return window.Length == 0 ? 0 : window.Max() - window.Min();
        }

        private static IEnumerable<List<int>> GroupContinuous(IEnumerable<int> orderedValues)
        {
            var group = new List<int>();
            int? previous = null;
            foreach (int value in orderedValues)
            {
                if (previous.HasValue && value != previous.Value + 1 && group.Count > 0)
                {
                    yield return group;
                    group = new List<int>();
                }
                group.Add(value);
                previous = value;
            }
            if (group.Count > 0) yield return group;
        }

        private static ProcessedResult CreateEmptyResult(RawResultData raw) => new()
        {
            StartingRGB = raw.StartingRGB,
            EndRGB = raw.EndRGB
        };
    }

    public class CulledSamples
    {
        public int[] SampleArray { get; set; } = Array.Empty<int>();
        public int NoiseLevel { get; set; }
    }
}
