using Microsoft.UI.Xaml;
using ScottPlot;

namespace OSRTT_WinUI3.Services
{
    public static class ChartThemeService
    {
        public static readonly Color LightAxisColor = Color.FromHex("#323130");
        public static readonly Color LightGridColor = Color.FromHex("#18000000");
        public static readonly Color DarkAxisColor = Color.FromHex("#EDEBE9");
        public static readonly Color DarkGridColor = Color.FromHex("#26FFFFFF");
        public static readonly Color AccentSeriesColor = Color.FromHex("#60CDFF");
        public static readonly Color ReferenceSeriesColor = Color.FromHex("#A19F9D");

        public static void ApplyTheme(ScottPlot.WinUI.WinUIPlot chart, ElementTheme? theme = null)
        {
            ApplyToPlot(chart.Plot, theme);
        }

        public static void ApplyToPlot(Plot plot, ElementTheme? theme = null)
        {
            bool isDark = theme == ElementTheme.Dark ||
                          (theme is null && Application.Current?.RequestedTheme == ApplicationTheme.Dark);
            var axisColor = isDark ? DarkAxisColor : LightAxisColor;
            var gridColor = isDark ? DarkGridColor : LightGridColor;

            plot.FigureBackground.Color = Colors.Transparent;
            plot.DataBackground.Color = Colors.Transparent;
            plot.Axes.Color(axisColor);
            plot.Grid.MajorLineColor = gridColor;
            plot.Legend.FontColor = axisColor;
        }

        public static Color DataSeriesColor(ElementTheme theme)
        {
            return theme == ElementTheme.Dark
                ? AccentSeriesColor
                : Color.FromHex("#0078D4");
        }

        public static Color ReferenceSeriesColorFor(ElementTheme theme)
        {
            return theme == ElementTheme.Dark
                ? Color.FromHex("#C8C6C4")
                : Color.FromHex("#605E5C");
        }
    }
}
