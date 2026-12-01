using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.Model.Storage;
using ProsumentEneaItmTool.UI.Utils;

namespace ProsumentEneaItmTool.UI
{
    /// <summary>
    /// One battery size in the table for choosing the capacity.
    /// </summary>
    public class StorageSizeRow
    {
        public StorageSizeRow(StorageVariant variant, bool isSelected)
        {
            Variant = variant;
            IsSelected = isSelected;
        }

        public StorageVariant Variant { get; }

        public bool IsSelected { get; }

        public string PaybackText => Variant.PaybackYears is double years ? $"{years:N1}" : "–";
    }

    /// <summary>
    /// One settlement period without and with the battery.
    /// </summary>
    public class StoragePeriodRow
    {
        public StoragePeriodRow(BillPeriod without, BillPeriod with)
        {
            Without = without;
            With = with;
        }

        public BillPeriod Without { get; }

        public BillPeriod With { get; }

        public string PeriodText => $"{Without.Start:dd.MM.yyyy} – {Without.End.AddDays(-1):dd.MM.yyyy}" + (Without.IsComplete ? string.Empty : " (w toku)");

        /// <summary>
        /// Rounded to whole grosze, so a tiny negative difference is not shown as "-0,00".
        /// </summary>
        public double Saving => Math.Round(Without.Gross - With.Gross, 2) + 0.0;
    }

    /// <summary>
    /// Simulation of a home battery on the imported data: bills with and without it.
    /// </summary>
    internal class StorageVM : ObservableObject
    {
        private readonly BillingVM _billing;
        private readonly IUserDialogs _userDialogs;

        private double _capacityKwh = 10;
        private double _powerKw = 5;
        private double _efficiencyPercent = 90;
        private double _costPerKwh = 2000;
        private StorageComparison? _comparison;
        private bool _isCalculating;
        private int _requestId;

        public StorageVM(BillingVM billing, IUserDialogs userDialogs)
        {
            _billing = billing;
            _userDialogs = userDialogs;

            _billing.ResultUpdated += (_, _) => _ = RecalculateAsync();
        }

        public event EventHandler? ResultUpdated;

        public double CapacityKwh
        {
            get => _capacityKwh;
            set => SetParameter(ref _capacityKwh, value, 0.5, 100, "Pojemność musi być z zakresu od 0,5 do 100 kWh.");
        }

        public double PowerKw
        {
            get => _powerKw;
            set => SetParameter(ref _powerKw, value, 0.5, 50, "Moc musi być z zakresu od 0,5 do 50 kW.");
        }

        public double EfficiencyPercent
        {
            get => _efficiencyPercent;
            set => SetParameter(ref _efficiencyPercent, value, 50, 100, "Sprawność musi być z zakresu od 50 do 100%.");
        }

        public double CostPerKwh
        {
            get => _costPerKwh;
            set => SetParameter(ref _costPerKwh, value, 0, 100000, "Koszt nie może być ujemny.");
        }

        public StorageComparison? Comparison
        {
            get => _comparison;
            private set => SetProperty(ref _comparison, value);
        }

        public bool IsCalculating
        {
            get => _isCalculating;
            private set => SetProperty(ref _isCalculating, value);
        }

        public ObservableCollection<StorageSizeRow> Sizes { get; } = [];

        public ObservableCollection<StoragePeriodRow> Periods { get; } = [];

        private StorageVariant? Selected => Comparison?.Selected;

        // Texts of the summary strip.

        public string SavingsText => Selected is { } x ? $"{x.YearlySavings:N0}" : "–";

        public string SavingsSubText => Comparison is { } c ? $"brutto, średnio z {c.Years:N1} lat danych" : "brak danych";

        public string PaybackText => Selected?.PaybackYears is double years ? $"{years:N1}" : "–";

        public string PaybackSubText => Selected is { } x
            ? x.PaybackYears is null ? "magazyn nic nie oszczędza" : $"koszt {x.Cost:N0} zł"
            : string.Empty;

        public string TakenLessText => Selected is { } x ? $"{x.TakenLessPerYear:N0}" : "–";

        public string TakenLessSubText => Selected is { } x && Comparison is { } c && c.Baseline.Periods.Sum(p => p.ConsumedKwh) is var taken and > 0
            ? $"{x.TakenLessPerYear * c.Years / taken:P0} poboru z sieci"
            : string.Empty;

        public string FedLessText => Selected is { } x ? $"{x.FedLessPerYear:N0}" : "–";

        public string CyclesText => Selected is { } x ? $"{x.CyclesPerYear:N0}" : "–";

        public string Note => _billing.IsNetMetering
            ? "W systemie opustów nadwyżka i tak wraca jako opust (0,8 lub 0,7), więc magazyn zyskuje tylko pozostałą część energii, pomniejszoną o straty. Większy zysk daje przy net-billingu, gdzie energia oddana jest tania, a pobrana droga."
            : "W net-billingu magazyn zastępuje tanio sprzedaną nadwyżkę (depozyt) energią, której nie trzeba kupować po pełnej cenie z dystrybucją.";

        /// <summary>
        /// Recalculates with the current billing settings and prices.
        /// </summary>
        public async Task RecalculateAsync()
        {
            var records = _billing.Records;
            var inputFor = _billing.CreateInputFactory();
            var battery = new BatterySettings(CapacityKwh, PowerKw, EfficiencyPercent / 100);
            var costPerKwh = CostPerKwh;

            var requestId = ++_requestId;
            IsCalculating = true;
            try
            {
                var comparison = await Task.Run(() => StorageCalculator.Compare(records, inputFor, battery, costPerKwh));

                // Newer parameters have been entered in the meantime.
                if (requestId != _requestId)
                {
                    return;
                }

                Apply(comparison);
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się policzyć symulacji magazynu.\r\n\r\n{e.Message}");
            }
            finally
            {
                if (requestId == _requestId)
                {
                    IsCalculating = false;
                }
            }
        }

        private void Apply(StorageComparison? comparison)
        {
            Comparison = comparison;

            Sizes.Clear();
            Periods.Clear();
            if (comparison is not null)
            {
                foreach (var size in comparison.Sizes)
                {
                    Sizes.Add(new StorageSizeRow(size, ReferenceEquals(size, comparison.Selected)));
                }

                foreach (var (without, with) in comparison.Baseline.Periods.Zip(comparison.Selected.Bills.Periods).Reverse())
                {
                    Periods.Add(new StoragePeriodRow(without, with));
                }
            }

            // The summary texts depend on the comparison.
            OnPropertyChanged(string.Empty);
            ResultUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void SetParameter(ref double field, double value, double min, double max, string message, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        {
            // The binding shows the exception message as a validation error.
            if (double.IsNaN(value) || value < min || value > max)
            {
                throw new ArgumentOutOfRangeException(nameof(value), message);
            }

            if (SetProperty(ref field, value, propertyName))
            {
                _ = RecalculateAsync();
            }
        }
    }
}
