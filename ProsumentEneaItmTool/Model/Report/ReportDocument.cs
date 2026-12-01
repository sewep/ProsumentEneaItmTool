using System.Globalization;
using System.IO;
using ProsumentEneaItmTool.Model.Analysis;
using ProsumentEneaItmTool.Model.Billing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ProsumentEneaItmTool.Model.Report
{
    /// <summary>
    /// The PDF report: energy of the selected range, the Analysis charts, the bills, the invoices and the gaps in the data.
    /// </summary>
    public static class ReportDocument
    {
        private const string FontFamily = "Segoe UI";
        private const string TextColor = "#1F2933";
        private const string DimColor = "#5B6670";
        private const string LineColor = "#C9CFD6";
        private const string HeaderBackground = "#F1F3F5";
        private const string AccentColor = "#B8741A";
        private const string MarkedColor = "#C0392B";

        /// <summary>
        /// A difference to the invoice above this part of the invoice value is marked.
        /// </summary>
        private const double MarkedDifference = 0.02;

        private static readonly CultureInfo _culture = CultureInfo.GetCultureInfo("pl-PL");

        public static void Generate(ReportData data, Stream stream)
        {
            // Free for individuals and open source projects, the application is open source (MIT).
            QuestPDF.Settings.License = LicenseType.Community;
            // Segoe UI comes with Windows and has the Polish letters.
            QuestPDF.Settings.UseSystemFonts = true;

            Document.Create(container => container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.5f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontFamily(FontFamily).FontSize(9).FontColor(TextColor));

                page.Header().Element(x => ComposeHeader(x, data));
                page.Content().PaddingVertical(8).Column(column =>
                {
                    column.Spacing(6);
                    ComposeEnergy(column, data);
                    ComposeAnalysis(column, data);
                    ComposeBills(column, data);
                    ComposeInvoices(column, data);
                    ComposeGaps(column, data);
                });
                page.Footer().AlignCenter().Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontSize(8).FontColor(DimColor));
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            })).GeneratePdf(stream);
        }

        private static void ComposeHeader(IContainer container, ReportData data)
        {
            container.BorderBottom(0.5f).BorderColor(LineColor).PaddingBottom(4).Row(row =>
            {
                row.RelativeItem().Column(column =>
                {
                    column.Item().Text("Raport prosumenta").FontSize(14).Bold();
                    column.Item().Text($"Zakres danych: {data.RangeFrom.ToString("dd.MM.yyyy", _culture)} – {data.RangeTo.ToString("dd.MM.yyyy", _culture)}")
                        .FontColor(DimColor);
                });
                row.AutoItem().AlignBottom().Text($"Prosument Enea Itm Tool · {data.GeneratedAt.ToString("dd.MM.yyyy HH:mm", _culture)}")
                    .FontSize(8).FontColor(DimColor);
            });
        }

        #region Sections

        private static void ComposeEnergy(ColumnDescriptor column, ReportData data)
        {
            SectionTitle(column, "Energia w wybranym zakresie", first: true);
            column.Item().Element(x => Readouts(x, data.EnergyReadouts));

            if (data.MonthsChart is not null)
            {
                Chart(column, data.MonthsChart, "Pobrana i wysłana w miesiącach (po bilansowaniu); miesiące bez pełnych danych są jaśniejsze.");
            }

            if (data.Months.Count == 0)
            {
                Note(column, "Brak danych w wybranym zakresie.");
                return;
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1.2f);
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn(1.1f);
                });
                table.Header(header =>
                {
                    HeaderCell(header.Cell(), "Miesiąc", left: true);
                    HeaderCell(header.Cell(), "Pobrana po bil. [kWh]");
                    HeaderCell(header.Cell(), "Wysłana po bil. [kWh]");
                    HeaderCell(header.Cell(), "Różnica [kWh]");
                    HeaderCell(header.Cell(), "Pobrana przed bil. [kWh]");
                    HeaderCell(header.Cell(), "Wysłana przed bil. [kWh]");
                    HeaderCell(header.Cell(), "Dane");
                });

                foreach (var month in data.Months)
                {
                    Cell(table.Cell(), month.Month.ToString("MM.yyyy", _culture), left: true);
                    Cell(table.Cell(), Number(month.TakenAfterBalancing));
                    Cell(table.Cell(), Number(month.FedAfterBalancing));
                    Cell(table.Cell(), Signed(month.FedAfterBalancing - month.TakenAfterBalancing, "#,##0"));
                    Cell(table.Cell(), Number(month.TakenBeforeBalancing));
                    Cell(table.Cell(), Number(month.FedBeforeBalancing));
                    Cell(table.Cell(), month.IsComplete ? "pełne" : month.Coverage.ToString("P0", _culture), dim: !month.IsComplete);
                }

                Cell(table.Cell(), "Razem", left: true, bold: true);
                Cell(table.Cell(), Number(data.Months.Sum(x => x.TakenAfterBalancing)), bold: true);
                Cell(table.Cell(), Number(data.Months.Sum(x => x.FedAfterBalancing)), bold: true);
                Cell(table.Cell(), Signed(data.Months.Sum(x => x.FedAfterBalancing - x.TakenAfterBalancing), "#,##0"), bold: true);
                Cell(table.Cell(), Number(data.Months.Sum(x => x.TakenBeforeBalancing)), bold: true);
                Cell(table.Cell(), Number(data.Months.Sum(x => x.FedBeforeBalancing)), bold: true);
                Cell(table.Cell(), string.Empty);
            });
        }

        private static void ComposeAnalysis(ColumnDescriptor column, ReportData data)
        {
            if (data.MapChart is null && data.ProfileChart is null && data.YearsChart is null)
            {
                return;
            }

            column.Item().PageBreak();
            SectionTitle(column, "Analiza", first: true);

            if (data.MapChart is not null)
            {
                Chart(column, data.MapChart,
                    "Bilans każdej godziny każdego dnia (wysłana minus pobrana, po bilansowaniu): niebieski to nadwyżka, czerwony to pobór. " +
                    "Kolumna to dzień, wiersz to godzina doby; skala kończy się na wartości, której nie przekracza 99% godzin.");
            }

            if (data.ProfileChart is not null)
            {
                Chart(column, data.ProfileChart, "Profil doby: średnia pobrana i wysłana energia w każdej godzinie, ze wszystkich dni zakresu.");
            }

            if (data.YearsChart is not null)
            {
                Chart(column, data.YearsChart, "Rok do roku: bilans tych samych miesięcy w kolejnych latach (tylko pełne miesiące; im nowszy rok, tym mocniejszy kolor).");
            }
        }

        private static void ComposeBills(ColumnDescriptor column, ReportData data)
        {
            column.Item().PageBreak();
            SectionTitle(column, "Rachunek", first: true);
            Note(column, data.BillingSettingsText + " Liczone ze wszystkich zaimportowanych danych, z cennikiem z zakładki Rachunek.");
            column.Item().Element(x => Readouts(x, data.BillingReadouts));

            if (data.Periods.Count == 0)
            {
                Note(column, "Brak okresów rozliczeniowych: nie ma zaimportowanych danych.");
                return;
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1.9f);
                    columns.RelativeColumn(1.5f);
                    for (var i = 0; i < 8; i++)
                    {
                        columns.RelativeColumn();
                    }
                });
                table.Header(header =>
                {
                    HeaderCell(header.Cell(), "Okres", left: true);
                    HeaderCell(header.Cell(), "Stan", left: true);
                    HeaderCell(header.Cell(), "Pobrana [kWh]");
                    HeaderCell(header.Cell(), "Wysłana [kWh]");
                    HeaderCell(header.Cell(), "Do zapłaty [kWh]");
                    HeaderCell(header.Cell(), data.IsNetMetering ? "Przepadło [kWh]" : "Depozyt użyty [zł]");
                    HeaderCell(header.Cell(), "Energia [zł]");
                    HeaderCell(header.Cell(), "Opłaty zmienne [zł]");
                    HeaderCell(header.Cell(), "Opłaty stałe [zł]");
                    HeaderCell(header.Cell(), "Brutto [zł]");
                });

                foreach (var period in data.Periods)
                {
                    Cell(table.Cell(), $"{period.Start.ToString("dd.MM.yyyy", _culture)} – {period.End.AddDays(-1).ToString("dd.MM.yyyy", _culture)}", left: true, small: true);
                    Cell(table.Cell(), StateText(period), left: true, small: true, dim: true);
                    Cell(table.Cell(), Number(period.ConsumedKwh), small: true);
                    Cell(table.Cell(), Number(period.FedKwh), small: true);
                    Cell(table.Cell(), Number(period.ToPayKwh), small: true);
                    Cell(table.Cell(), data.IsNetMetering ? Number(period.ExpiredKwh) : Money(period.DepositUsed), small: true);
                    Cell(table.Cell(), Money(period.EnergyCost), small: true);
                    Cell(table.Cell(), Money(period.NetworkVariableCost + period.OtherVariableCost), small: true);
                    Cell(table.Cell(), Money(period.FixedCost), small: true);
                    Cell(table.Cell(), Money(period.Gross), small: true, bold: true);
                }
            });
        }

        private static void ComposeInvoices(ColumnDescriptor column, ReportData data)
        {
            SectionTitle(column, "Faktury a dane");
            if (data.Invoices.Count == 0)
            {
                Note(column, "Nie wpisano faktur (zakładka Faktury).");
                return;
            }

            Note(column, "Faktura / wartość z danych; pod spodem różnica (dane minus faktura). Do zapłaty i brutto liczone jak w zakładce Rachunek, " +
                         "z odczytem w pierwszym dniu faktury, tylko dla okresu pełnych miesięcy. Różnica ponad 2% jest wyróżniona.");

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1.6f);
                    columns.RelativeColumn(0.7f);
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn(1.2f);
                });
                table.Header(header =>
                {
                    HeaderCell(header.Cell(), "Okres z faktury", left: true);
                    HeaderCell(header.Cell(), "Dane");
                    HeaderCell(header.Cell(), "Pobrana [kWh]");
                    HeaderCell(header.Cell(), "Wysłana [kWh]");
                    HeaderCell(header.Cell(), "Do zapłaty [kWh]");
                    HeaderCell(header.Cell(), "Brutto [zł]");
                });

                foreach (var comparison in data.Invoices)
                {
                    var invoice = comparison.Invoice;
                    var calculated = comparison.Calculated;
                    Cell(table.Cell(), $"{invoice.From.ToString("dd.MM.yyyy", _culture)} – {invoice.To.ToString("dd.MM.yyyy", _culture)}", left: true);
                    Cell(table.Cell(), comparison.HasAllData ? "pełne" : comparison.Coverage.ToString("P0", _culture), dim: !comparison.HasAllData);
                    ValueCell(table.Cell(), invoice.ConsumedKwh, comparison.DataConsumedKwh, "#,##0");
                    ValueCell(table.Cell(), invoice.FedKwh, comparison.DataFedKwh, "#,##0");
                    ValueCell(table.Cell(), invoice.ToPayKwh, calculated?.ToPayKwh, "#,##0");
                    ValueCell(table.Cell(), invoice.GrossAmount, calculated?.Gross, "#,##0.00");
                }
            });
        }

        private static void ComposeGaps(ColumnDescriptor column, ReportData data)
        {
            SectionTitle(column, "Luki w danych");
            if (data.Gaps.Count == 0)
            {
                Note(column, "W zaimportowanych danych nie brakuje żadnej godziny i nie ma podejrzanych ciągów zer.");
                return;
            }

            Note(column, "Cały zaimportowany okres. Brak danych zaniża rachunek i wykresy; same zera przez co najmniej " +
                         $"{DataGaps.MinZeroHours} godziny to zwykle przerwa w zasilaniu albo w pracy licznika.");

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(2);
                    columns.RelativeColumn(2);
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                });
                table.Header(header =>
                {
                    HeaderCell(header.Cell(), "Od", left: true);
                    HeaderCell(header.Cell(), "Do", left: true);
                    HeaderCell(header.Cell(), "Rodzaj", left: true);
                    HeaderCell(header.Cell(), "Godzin");
                });

                foreach (var gap in data.Gaps)
                {
                    Cell(table.Cell(), gap.From.ToString("dd.MM.yyyy HH:mm", _culture), left: true);
                    Cell(table.Cell(), gap.To.ToString("dd.MM.yyyy HH:mm", _culture), left: true);
                    Cell(table.Cell(), gap.Kind == DataGapKind.Missing ? "brak danych" : "same zera", left: true);
                    Cell(table.Cell(), gap.Hours.ToString("N0", _culture));
                }
            });
        }

        #endregion

        #region Building blocks

        private static void SectionTitle(ColumnDescriptor column, string title, bool first = false)
        {
            column.Item().PaddingTop(first ? 2 : 12).Text(title.ToUpper(_culture)).FontSize(10).Bold().FontColor(AccentColor);
        }

        private static void Note(ColumnDescriptor column, string text)
        {
            column.Item().Text(text).FontSize(8).FontColor(DimColor);
        }

        private static void Chart(ColumnDescriptor column, byte[] image, string caption)
        {
            column.Item().ShowEntire().Column(chart =>
            {
                chart.Item().Image(image).FitWidth();
                chart.Item().PaddingBottom(4).Text(caption).FontSize(8).FontColor(DimColor);
            });
        }

        private static void Readouts(IContainer container, IReadOnlyList<ReportReadout> readouts)
        {
            if (readouts.Count == 0)
            {
                return;
            }

            container.Border(0.5f).BorderColor(LineColor).Row(row =>
            {
                for (var i = 0; i < readouts.Count; i++)
                {
                    var readout = readouts[i];
                    var item = row.RelativeItem();
                    if (i > 0)
                    {
                        item = item.BorderLeft(0.5f).BorderColor(LineColor);
                    }

                    item.Padding(6).Column(cell =>
                    {
                        cell.Item().Text(readout.Label).FontSize(7).FontColor(DimColor);
                        cell.Item().Text(readout.Value).FontSize(13).Bold();
                        if (!string.IsNullOrEmpty(readout.Sub))
                        {
                            cell.Item().Text(readout.Sub).FontSize(7).FontColor(DimColor);
                        }
                    });
                }
            });
        }

        private static void HeaderCell(IContainer container, string text, bool left = false)
        {
            var cell = container.Background(HeaderBackground).BorderBottom(0.5f).BorderColor(LineColor).PaddingVertical(3).PaddingHorizontal(4);
            (left ? cell.AlignLeft() : cell.AlignRight()).Text(text).FontSize(7).SemiBold().FontColor(DimColor);
        }

        private static void Cell(IContainer container, string text, bool left = false, bool bold = false, bool dim = false, bool small = false)
        {
            var cell = container.BorderBottom(0.25f).BorderColor(LineColor).PaddingVertical(2).PaddingHorizontal(4);
            var span = (left ? cell.AlignLeft() : cell.AlignRight()).Text(text).FontSize(small ? 7.5f : 8.5f);
            if (bold)
            {
                span.SemiBold();
            }

            if (dim)
            {
                span.FontColor(DimColor);
            }
        }

        /// <summary>
        /// "invoice / data" and under it the difference, marked when it is above 2% of the invoice value.
        /// </summary>
        private static void ValueCell(IContainer container, double? invoice, double? calculated, string format)
        {
            var cell = container.BorderBottom(0.25f).BorderColor(LineColor).PaddingVertical(2).PaddingHorizontal(4).AlignRight();
            cell.Column(column =>
            {
                var invoiceText = invoice is double i ? i.ToString(format, _culture) : "–";
                var calculatedText = calculated is double c ? c.ToString(format, _culture) : "–";
                column.Item().AlignRight().Text($"{invoiceText} / {calculatedText}").FontSize(8.5f);

                if (invoice is double a && calculated is double b)
                {
                    var difference = b - a;
                    var share = a != 0 ? difference / a : 0;
                    var marked = Math.Abs(share) > MarkedDifference && Math.Abs(difference) >= 1;
                    var text = a != 0
                        ? $"{Signed(difference, format)} ({share.ToString("+0.0%;-0.0%;0%", _culture)})"
                        : Signed(difference, format);
                    column.Item().AlignRight().Text(text).FontSize(7.5f).FontColor(marked ? MarkedColor : DimColor);
                }
            });
        }

        private static string StateText(BillPeriod period) => period switch
        {
            { IsComplete: false } => $"w toku, dane do {period.DataTo.AddHours(-1).ToString("dd.MM.yyyy", _culture)}",
            _ when period.DataFrom > period.Start => $"rozliczony, dane od {period.DataFrom.ToString("dd.MM.yyyy", _culture)}",
            _ => "rozliczony"
        };

        private static string Number(double value) => value.ToString("#,##0", _culture);

        private static string Money(double value) => value.ToString("#,##0.00", _culture);

        private static string Signed(double value, string format) => value.ToString($"+{format};-{format};0", _culture);

        #endregion
    }
}
