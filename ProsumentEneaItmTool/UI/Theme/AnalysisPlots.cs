using ProsumentEneaItmTool.Model.Analysis;
using ScottPlot;
using ScottPlot.Plottables;

namespace ProsumentEneaItmTool.UI.Theme
{
    /// <summary>
    /// What the Analysis charts show and on which surface.
    /// </summary>
    internal record AnalysisPlotOptions(bool BeforeBalancing, EnergyValue Value, PlotPalette Palette)
    {
        public string BalancingSuffix => BeforeBalancing ? " przed bil." : " po bil.";

        public double Taken(MonthEnergy month) => BeforeBalancing ? month.TakenBeforeBalancing : month.TakenAfterBalancing;

        public double Fed(MonthEnergy month) => BeforeBalancing ? month.FedBeforeBalancing : month.FedAfterBalancing;

        /// <summary>
        /// Taken, fed or balance (fed minus taken) of the month, as chosen by <see cref="Value"/>.
        /// </summary>
        public double ValueOf(MonthEnergy month) => Value switch
        {
            EnergyValue.Taken => Taken(month),
            EnergyValue.Fed => Fed(month),
            _ => Fed(month) - Taken(month)
        };

        public string ValueLabel => Value switch
        {
            EnergyValue.Taken => "pobrana" + BalancingSuffix + " [kWh]",
            EnergyValue.Fed => "wysłana" + BalancingSuffix + " [kWh]",
            _ => "bilans" + BalancingSuffix + " [kWh]"
        };
    }

    /// <summary>
    /// Drawing of the Analysis charts, shared by the Analysis tab (dark) and the PDF report (light).
    /// Every method clears the plot and applies the palette; the caller refreshes or renders it.
    /// </summary>
    internal static class AnalysisPlots
    {
        public static readonly string[] MonthNames =
            ["styczeń", "luty", "marzec", "kwiecień", "maj", "czerwiec", "lipiec", "sierpień", "wrzesień", "październik", "listopad", "grudzień"];

        private static readonly string[] _monthShortNames =
            ["sty", "lut", "mar", "kwi", "maj", "cze", "lip", "sie", "wrz", "paź", "lis", "gru"];

        // Months without complete data are drawn lighter.
        private const double IncompleteAlpha = 0.35;

        // The colour scale of the map ends at the value not exceeded by this part of the hours.
        private const double ScalePercentile = 0.99;

        // The oldest year is drawn with this part of the colour, mixed with the background.
        private const double OldestYearStrength = 0.35;

        /// <summary>
        /// Taken and fed energy of each month. Returns the (hidden) span used to highlight a month.
        /// </summary>
        public static HorizontalSpan? DrawMonths(Plot plot, IReadOnlyList<MonthEnergy> months, AnalysisPlotOptions options)
        {
            plot.Clear();
            plot.Legend.ManualItems.Clear();
            var palette = options.Palette;

            if (months.Count == 0)
            {
                PlotTheme.Apply(plot, palette);
                return null;
            }

            // Added first, so it stays behind the bars.
            var highlight = AddHighlight(plot, -0.5, 0.5, palette);

            // Two bars per month: taken and fed.
            var bars = new List<Bar>();
            for (var i = 0; i < months.Count; i++)
            {
                var alpha = months[i].IsComplete ? 1.0 : IncompleteAlpha;
                bars.Add(new Bar { Position = i - 0.2, Value = options.Taken(months[i]), FillColor = PlotTheme.Consumed.WithAlpha(alpha), Size = 0.4 });
                bars.Add(new Bar { Position = i + 0.2, Value = options.Fed(months[i]), FillColor = PlotTheme.Fed.WithAlpha(alpha), Size = 0.4 });
            }

            plot.Add.Bars(bars);

            var step = Math.Max(1, (int)Math.Ceiling(months.Count / 18.0));
            var labelled = Enumerable.Range(0, months.Count).Where(i => i % step == 0).ToArray();
            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                labelled.Select(x => (double)x).ToArray(),
                labelled.Select(x => months[x].Month.ToString("MM.yy")).ToArray());
            plot.Axes.Left.Label.Text = "kWh";

            plot.Legend.ManualItems.Add(new LegendItem { LabelText = "Pobrana" + options.BalancingSuffix, FillColor = PlotTheme.Consumed });
            plot.Legend.ManualItems.Add(new LegendItem { LabelText = "Wysłana" + options.BalancingSuffix, FillColor = PlotTheme.Fed });
            plot.ShowLegend(Alignment.UpperLeft);

            PlotTheme.Apply(plot, palette);
            plot.Axes.Margins(bottom: 0);
            plot.Axes.AutoScale();
            return highlight;
        }

        /// <summary>
        /// Every hour of every day as one cell. Returns the colour bar panel (to remove before drawing again,
        /// clearing the plot leaves panels) and the (hidden) crosshair used to point at a cell.
        /// </summary>
        public static (ScottPlot.Panels.ColorBar? ColorBar, Crosshair? Crosshair) DrawMap(Plot plot, HourDayMap map, AnalysisPlotOptions options)
        {
            plot.Clear();
            var palette = options.Palette;
            var days = map.Days.Length;
            if (days == 0)
            {
                PlotTheme.Apply(plot, palette);
                return (null, null);
            }

            var values = options.Value switch
            {
                EnergyValue.Taken => map.Taken,
                EnergyValue.Fed => map.Fed,
                _ => map.Balance()
            };
            var top = ScaleTop(values);

            var heatmap = plot.Add.Heatmap(values);
            // Row 0 (midnight) at the top, so a day reads from top to bottom.
            heatmap.Rectangle = new CoordinateRect(0, days, 0, HourDayMap.HoursInDay);
            heatmap.Smooth = false;
            heatmap.NaNCellColor = palette.Background;
            (heatmap.Colormap, heatmap.ManualRange) = options.Value switch
            {
                EnergyValue.Taken => (new ScottPlot.Colormaps.CustomInterpolated([palette.MapLow, PlotTheme.Consumed]), new ScottPlot.Range(0, top)),
                EnergyValue.Fed => ((IColormap)new ScottPlot.Colormaps.CustomInterpolated([palette.MapLow, PlotTheme.Fed]), new ScottPlot.Range(0, top)),
                _ => (new ScottPlot.Colormaps.CustomInterpolated([PlotTheme.Consumed, palette.MapNeutral, PlotTheme.Difference]), new ScottPlot.Range(-top, top))
            };

            var colorBar = plot.Add.ColorBar(heatmap);
            colorBar.Label = options.ValueLabel;
            StyleColorBar(colorBar, palette);

            var crosshair = plot.Add.Crosshair(0, 0);
            crosshair.IsVisible = false;
            crosshair.MarkerShape = MarkerShape.None;
            crosshair.LineColor = palette.Text.WithAlpha(0.8);
            crosshair.LinePattern = LinePattern.Dashed;

            var hours = Enumerable.Range(0, HourDayMap.HoursInDay / 3).Select(x => x * 3).ToArray();
            plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                hours.Select(HourCenter).ToArray(),
                hours.Select(x => $"{x}:00").ToArray());
            plot.Axes.Bottom.TickGenerator = DayTicks(map.Days);
            plot.HideGrid();

            PlotTheme.Apply(plot, palette);
            plot.Axes.SetLimits(0, days, 0, HourDayMap.HoursInDay);
            return (colorBar, crosshair);
        }

        /// <summary>
        /// Average taken and fed energy of each hour of the day. Returns the (hidden) span used to highlight an hour.
        /// </summary>
        public static HorizontalSpan? DrawProfile(Plot plot, IReadOnlyList<ProfileHour> profile, AnalysisPlotOptions options)
        {
            plot.Clear();
            var palette = options.Palette;
            if (profile.All(x => x.Days == 0))
            {
                PlotTheme.Apply(plot, palette);
                return null;
            }

            // Added first, so it stays behind the lines.
            var highlight = AddHighlight(plot, 0, 1, palette);

            // A point in the middle of its hour.
            var hours = profile.Select(x => x.Hour + 0.5).ToArray();
            AddLine(plot, hours, profile.Select(x => x.AverageTaken).ToArray(), "Pobrana" + options.BalancingSuffix, PlotTheme.Consumed, 2, 6);
            AddLine(plot, hours, profile.Select(x => x.AverageFed).ToArray(), "Wysłana" + options.BalancingSuffix, PlotTheme.Fed, 2, 6);

            var ticks = Enumerable.Range(0, HourDayMap.HoursInDay / 3 + 1).Select(x => x * 3).ToArray();
            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                ticks.Select(x => (double)x).ToArray(),
                ticks.Select(x => $"{x}:00").ToArray());
            plot.Axes.Left.Label.Text = "kWh w godzinie, średnio";
            plot.ShowLegend(Alignment.UpperLeft);

            PlotTheme.Apply(plot, palette);
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsX(0, HourDayMap.HoursInDay);
            plot.Axes.SetLimitsY(0, plot.Axes.GetLimits().Top);
            return highlight;
        }

        /// <summary>
        /// The same months of each year, one line per year. Returns the (hidden) span used to highlight a month
        /// and the legend panel (to remove before drawing again, clearing the plot leaves panels).
        /// </summary>
        public static (HorizontalSpan? Highlight, ScottPlot.Panels.LegendPanel? Legend) DrawYears(Plot plot, IReadOnlyList<YearMonths> years, AnalysisPlotOptions options)
        {
            plot.Clear();
            var palette = options.Palette;
            if (years.Count == 0)
            {
                PlotTheme.Apply(plot, palette);
                return (null, null);
            }

            // Added first, so it stays behind the lines.
            var highlight = AddHighlight(plot, -0.5, 0.5, palette);

            if (options.Value == EnergyValue.Balance)
            {
                plot.Add.HorizontalLine(0, color: palette.ZeroLine);
            }

            var hue = options.Value switch
            {
                EnergyValue.Taken => PlotTheme.Consumed,
                EnergyValue.Fed => PlotTheme.Fed,
                _ => PlotTheme.Difference
            };

            for (var i = 0; i < years.Count; i++)
            {
                var year = years[i];
                // Years are in order, so one hue from dim (oldest) to full (newest).
                var strength = years.Count == 1 ? 1 : OldestYearStrength + (1 - OldestYearStrength) * i / (years.Count - 1);
                var color = Mix(palette.Background, hue, strength);

                var runs = YearOverYear.Runs(year);
                for (var r = 0; r < runs.Count; r++)
                {
                    // The newest year is the one compared with the others, it stands out a bit more.
                    // One legend entry per year.
                    AddLine(plot,
                        runs[r].Select(x => (double)x).ToArray(),
                        runs[r].Select(x => options.ValueOf(year.Months[x]!)).ToArray(),
                        r == 0 ? year.Year.ToString() : string.Empty,
                        color,
                        i == years.Count - 1 ? 3 : 2,
                        7);
                }
            }

            var months = Enumerable.Range(0, YearOverYear.MonthsInYear).ToArray();
            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                months.Select(x => (double)x).ToArray(),
                months.Select(x => _monthShortNames[x]).ToArray());
            plot.Axes.Left.Label.Text = options.ValueLabel;
            // Outside the data: the lines cross every corner of the chart. Several years can end in the same point,
            // so the years are not written next to the lines.
            var legend = plot.ShowLegend(Edge.Right);

            PlotTheme.Apply(plot, palette);
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsX(-0.5, YearOverYear.MonthsInYear - 0.5);
            return (highlight, legend);
        }

        /// <summary>
        /// Y coordinate of the middle of the row of the given hour on the map.
        /// </summary>
        public static double HourCenter(int hour) => HourDayMap.HoursInDay - hour - 0.5;

        private static HorizontalSpan AddHighlight(Plot plot, double x1, double x2, PlotPalette palette)
        {
            var highlight = plot.Add.HorizontalSpan(x1, x2, palette.Grid.WithAlpha(0.8));
            highlight.LineStyle.Width = 0;
            highlight.IsVisible = false;
            return highlight;
        }

        private static void AddLine(Plot plot, double[] xs, double[] ys, string legend, Color color, float width, float markerSize)
        {
            var line = plot.Add.Scatter(xs, ys);
            line.LegendText = legend;
            line.Color = color;
            line.LineWidth = width;
            line.MarkerSize = markerSize;
        }

        /// <summary>
        /// Upper end of the colour scale: the value not exceeded by most of the hours, so single peaks do not fade the rest.
        /// </summary>
        private static double ScaleTop(double[,] values)
        {
            var magnitudes = values.Cast<double>().Where(x => !double.IsNaN(x)).Select(Math.Abs).Order().ToArray();
            if (magnitudes.Length == 0)
            {
                return 1;
            }

            var top = magnitudes[(int)(ScalePercentile * (magnitudes.Length - 1))];
            return top > 0 ? top : Math.Max(magnitudes[^1], 0.1);
        }

        /// <summary>
        /// Short ranges are labelled by weeks, longer ones by the first days of months.
        /// </summary>
        private static ScottPlot.TickGenerators.NumericManual DayTicks(DateTime[] days)
        {
            int[] labelled;
            string format;
            if (days.Length <= 62)
            {
                labelled = Enumerable.Range(0, days.Length).Where(i => i % 7 == 0).ToArray();
                format = "dd.MM";
            }
            else
            {
                var monthStarts = Enumerable.Range(0, days.Length).Where(i => days[i].Day == 1).ToArray();
                var step = Math.Max(1, (int)Math.Ceiling(monthStarts.Length / 16.0));
                labelled = monthStarts.Where((_, i) => i % step == 0).ToArray();
                format = "MM.yy";
            }

            return new ScottPlot.TickGenerators.NumericManual(
                labelled.Select(x => x + 0.5).ToArray(),
                labelled.Select(x => days[x].ToString(format)).ToArray());
        }

        private static void StyleColorBar(ScottPlot.Panels.ColorBar colorBar, PlotPalette palette)
        {
            colorBar.LabelStyle.ForeColor = palette.TextDim;
            colorBar.LabelStyle.FontName = PlotTheme.FontName;
            colorBar.Axis.TickLabelStyle.ForeColor = palette.Axis;
            colorBar.Axis.TickLabelStyle.FontName = PlotTheme.FontName;
            colorBar.Axis.MajorTickStyle.Color = palette.Axis;
            colorBar.Axis.MinorTickStyle.Color = palette.Axis;
            colorBar.Axis.FrameLineStyle.Color = palette.Line;
        }

        private static Color Mix(Color from, Color to, double strength)
        {
            byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * strength);
            return new Color(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
        }
    }
}
