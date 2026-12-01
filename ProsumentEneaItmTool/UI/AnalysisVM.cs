using CommunityToolkit.Mvvm.ComponentModel;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;

namespace ProsumentEneaItmTool.UI
{
    /// <summary>
    /// Charts of the selected date range: energy of each month.
    /// </summary>
    internal class AnalysisVM : ObservableObject
    {
        private List<MonthEnergy> _months = [];
        private bool _showBeforeBalancing;

        /// <summary>
        /// Raised after the data or the way of showing it changes.
        /// </summary>
        public event EventHandler? ResultUpdated;

        public IReadOnlyList<MonthEnergy> Months => _months;

        public bool ShowBeforeBalancing
        {
            get => _showBeforeBalancing;
            set
            {
                if (SetProperty(ref _showBeforeBalancing, value))
                {
                    ResultUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string Summary
        {
            get
            {
                if (_months.Count == 0)
                {
                    return "Brak danych w wybranym zakresie.";
                }

                var incomplete = _months.Count(x => !x.IsComplete);
                var months = MonthsText(_months.Count);
                return incomplete == 0
                    ? $"{months}, wszystkie z pełnymi danymi."
                    : $"{months}, w tym niepełne: {incomplete} (jaśniejsze słupki).";
            }
        }

        public void Update(IEnumerable<ImportFileRecord> records)
        {
            _months = MonthlyEnergy.Aggregate(records);
            OnPropertyChanged(nameof(Months));
            OnPropertyChanged(nameof(Summary));
            ResultUpdated?.Invoke(this, EventArgs.Empty);
        }

        private static string MonthsText(int count)
        {
            var lastDigit = count % 10;
            var lastTwoDigits = count % 100;
            var word = count == 1
                ? "miesiąc"
                : lastDigit is >= 2 and <= 4 && lastTwoDigits is < 12 or > 14 ? "miesiące" : "miesięcy";
            return $"{count} {word}";
        }
    }
}
