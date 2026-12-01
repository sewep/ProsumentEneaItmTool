using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProsumentEneaItmTool.Model.Shifting;
using ProsumentEneaItmTool.UI.Utils;

namespace ProsumentEneaItmTool.UI
{
    /// <summary>
    /// Simulation of moving a flexible load (water heater, washing machine, car) to other hours.
    /// </summary>
    internal class ShiftVM : ObservableObject
    {
        private readonly BillingVM _billing;
        private readonly IUserDialogs _userDialogs;

        private double _dailyKwh = 4;
        private double _powerKw = 2;
        private int _fromStart = 17;
        private int _fromEnd = 23;
        private ShiftTarget _target = ShiftTarget.Surplus;
        private int _toStart = 22;
        private int _toEnd = 6;
        private ShiftComparison? _comparison;
        private bool _isCalculating;
        private bool _applyingPreset;
        private int _requestId;

        public ShiftVM(BillingVM billing, IUserDialogs userDialogs)
        {
            _billing = billing;
            _userDialogs = userDialogs;

            ApplyPresetCommand = new RelayCommand<string>(ApplyPreset);
            _billing.ResultUpdated += (_, _) => _ = RecalculateAsync();
        }

        public event EventHandler? ResultUpdated;

        public double DailyKwh
        {
            get => _dailyKwh;
            set => SetNumber(ref _dailyKwh, value, 0.1, 200, "Ilość musi być z zakresu od 0,1 do 200 kWh dziennie.");
        }

        public double PowerKw
        {
            get => _powerKw;
            set => SetNumber(ref _powerKw, value, 0.1, 50, "Moc musi być z zakresu od 0,1 do 50 kW.");
        }

        public int FromStart
        {
            get => _fromStart;
            set => SetHour(ref _fromStart, value);
        }

        public int FromEnd
        {
            get => _fromEnd;
            set => SetHour(ref _fromEnd, value);
        }

        public ShiftTarget Target
        {
            get => _target;
            set
            {
                if (SetProperty(ref _target, value))
                {
                    OnPropertyChanged(nameof(IsWindowTarget));
                    Changed();
                }
            }
        }

        public bool IsWindowTarget => Target == ShiftTarget.Window;

        public int ToStart
        {
            get => _toStart;
            set => SetHour(ref _toStart, value);
        }

        public int ToEnd
        {
            get => _toEnd;
            set => SetHour(ref _toEnd, value);
        }

        public ShiftComparison? Comparison
        {
            get => _comparison;
            private set => SetProperty(ref _comparison, value);
        }

        public bool IsCalculating
        {
            get => _isCalculating;
            private set => SetProperty(ref _isCalculating, value);
        }

        public ObservableCollection<StoragePeriodRow> Periods { get; } = [];

        /// <summary>
        /// Fills the parameters with an example: washing, water, car or night.
        /// </summary>
        public IRelayCommand<string> ApplyPresetCommand { get; }

        // Texts of the summary strip.

        public string SavingsText => Comparison is { } c ? $"{c.YearlySavings:N0}" : "–";

        public string SavingsSubText => Comparison is { } c ? $"brutto, średnio z {c.Years:N1} lat danych" : "brak danych";

        public string MovedText => Comparison is { } c ? $"{c.MovedPerYear:N0}" : "–";

        public string MovedSubText => Comparison is { } c && c.Years > 0
            ? $"średnio {c.Run.MovedKwh / Math.Max(1, c.Years * 365.25):N1} kWh dziennie z {DailyKwh:0.#} kWh"
            : string.Empty;

        public string OnSurplusText => Comparison is { } c ? $"{c.OnSurplusPerYear:N0}" : "–";

        public string OnSurplusSubText => Comparison is { } c && c.Run.MovedKwh > 0
            ? $"{c.Run.OnSurplusKwh / c.Run.MovedKwh:P0} przesuniętej energii"
            : string.Empty;

        public string TakenLessText => Comparison is { } c ? $"{c.TakenLessPerYear:N0}" : "–";

        public string Note => _billing.IsNetMetering
            ? "W systemie opustów energia oddana i tak wraca jako opust, więc zużycie własnej nadwyżki zamiast poboru wieczorem daje tylko pozostałą część (np. 20%). Przy taryfie strefowej liczy się też różnica cen stref."
            : "W net-billingu nadwyżka sprzedana do depozytu jest tania, a energia pobrana wieczorem droga, więc zużycie nadwyżki na miejscu daje wyraźną różnicę.";

        public async Task RecalculateAsync()
        {
            var records = _billing.Records;
            var inputFor = _billing.CreateInputFactory();
            var settings = new ShiftSettings(DailyKwh, PowerKw, FromStart, FromEnd, Target, ToStart, ToEnd);

            var requestId = ++_requestId;
            IsCalculating = true;
            try
            {
                var comparison = await Task.Run(() => ShiftCalculator.Compare(records, inputFor, settings));
                if (requestId != _requestId)
                {
                    return;
                }

                Apply(comparison);
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się policzyć przesunięcia zużycia.\r\n\r\n{e.Message}");
            }
            finally
            {
                if (requestId == _requestId)
                {
                    IsCalculating = false;
                }
            }
        }

        private void Apply(ShiftComparison? comparison)
        {
            Comparison = comparison;

            Periods.Clear();
            if (comparison is not null)
            {
                foreach (var (before, after) in comparison.Baseline.Periods.Zip(comparison.Shifted.Periods).Reverse())
                {
                    Periods.Add(new StoragePeriodRow(before, after));
                }
            }

            // The summary texts depend on the comparison.
            OnPropertyChanged(string.Empty);
            ResultUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void ApplyPreset(string? name)
        {
            (double Daily, double Power, int From, int FromEnd, ShiftTarget Target, int To, int ToEnd)? preset = name switch
            {
                "Washing" => (1.5, 2, 17, 22, ShiftTarget.Surplus, 10, 15),
                "Water" => (4, 2, 17, 23, ShiftTarget.Surplus, 10, 15),
                "Car" => (8, 7.4, 17, 23, ShiftTarget.Surplus, 10, 15),
                "Night" => (3, 3, 17, 22, ShiftTarget.Window, 22, 6),
                _ => null
            };

            if (preset is not { } p)
            {
                return;
            }

            // One recalculation for the whole example.
            _applyingPreset = true;
            try
            {
                DailyKwh = p.Daily;
                PowerKw = p.Power;
                FromStart = p.From;
                FromEnd = p.FromEnd;
                Target = p.Target;
                ToStart = p.To;
                ToEnd = p.ToEnd;
            }
            finally
            {
                _applyingPreset = false;
            }

            OnPropertyChanged(string.Empty);
            _ = RecalculateAsync();
        }

        private void Changed()
        {
            if (!_applyingPreset)
            {
                _ = RecalculateAsync();
            }
        }

        private void SetNumber(ref double field, double value, double min, double max, string message, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        {
            // The binding shows the exception message as a validation error.
            if (double.IsNaN(value) || value < min || value > max)
            {
                throw new ArgumentOutOfRangeException(nameof(value), message);
            }

            if (SetProperty(ref field, value, propertyName))
            {
                Changed();
            }
        }

        private void SetHour(ref int field, int value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        {
            if (value is < 0 or > 24)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Godzina musi być z zakresu od 0 do 24.");
            }

            if (SetProperty(ref field, value % 24, propertyName))
            {
                Changed();
            }
        }
    }
}
