using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.UI.Utils;

namespace ProsumentEneaItmTool.UI
{
    /// <summary>
    /// One value of an invoice next to the value from the data.
    /// </summary>
    public class InvoiceValue
    {
        /// <summary>
        /// A difference above this part of the invoice value is marked.
        /// </summary>
        public const double MarkedDifference = 0.02;

        public InvoiceValue(double? invoice, double? calculated, string format)
        {
            Invoice = invoice;
            Calculated = calculated;

            var invoiceText = invoice is double i ? i.ToString(format) : "–";
            var calculatedText = calculated is double c ? c.ToString(format) : "–";
            Text = $"{invoiceText} / {calculatedText}";

            if (invoice is double a && calculated is double b)
            {
                var difference = b - a;
                var share = a != 0 ? difference / a : 0;
                DifferenceText = a != 0
                    ? $"{difference.ToString("+" + format + ";-" + format + ";0")} ({share:+0.0%;-0.0%;0%})"
                    : difference.ToString("+" + format + ";-" + format + ";0");
                IsMarked = Math.Abs(share) > MarkedDifference && Math.Abs(difference) >= 1;
            }
            else
            {
                DifferenceText = string.Empty;
            }
        }

        public double? Invoice { get; }

        public double? Calculated { get; }

        /// <summary>
        /// "invoice / data".
        /// </summary>
        public string Text { get; }

        /// <summary>
        /// Data minus invoice, with the share of the invoice value.
        /// </summary>
        public string DifferenceText { get; }

        public bool IsMarked { get; }
    }

    public class InvoiceRow
    {
        public InvoiceRow(InvoiceComparison comparison)
        {
            var invoice = comparison.Invoice;
            var calculated = comparison.Calculated;

            Comparison = comparison;
            PeriodText = $"{invoice.From:dd.MM.yyyy} – {invoice.To:dd.MM.yyyy}";
            Consumed = new InvoiceValue(invoice.ConsumedKwh, comparison.DataConsumedKwh, "#,##0");
            Fed = new InvoiceValue(invoice.FedKwh, comparison.DataFedKwh, "#,##0");
            ToPay = new InvoiceValue(invoice.ToPayKwh, calculated?.ToPayKwh, "#,##0");
            Gross = new InvoiceValue(invoice.GrossAmount, calculated?.Gross, "#,##0.00");
            CoverageText = comparison.HasAllData ? "pełne" : $"{comparison.Coverage:P0} godzin";

            var notes = new List<string>();
            if (!comparison.HasAllData)
            {
                notes.Add("część godzin bez danych");
            }

            if (calculated is null && comparison.Coverage > 0)
            {
                notes.Add("rachunek liczony tylko dla pełnych miesięcy (np. 1.01–31.12)");
            }

            NoteText = string.Join("; ", notes);
        }

        public InvoiceComparison Comparison { get; }

        public string PeriodText { get; }

        public InvoiceValue Consumed { get; }

        public InvoiceValue Fed { get; }

        public InvoiceValue ToPay { get; }

        public InvoiceValue Gross { get; }

        public string CoverageText { get; }

        public string NoteText { get; }
    }

    /// <summary>
    /// Invoices entered by the user compared with the imported data and the calculated bills.
    /// </summary>
    internal class InvoicesVM : ObservableObject
    {
        private readonly BillingVM _billing;
        private readonly IInvoiceStore _store;
        private readonly IUserDialogs _userDialogs;

        private List<Invoice> _invoices = [];
        private InvoiceRow? _selectedRow;
        private DateTime? _newFrom;
        private DateTime? _newTo;
        private double? _newConsumedKwh;
        private double? _newFedKwh;
        private double? _newToPayKwh;
        private double? _newGrossAmount;
        private int _requestId;

        public InvoicesVM(BillingVM billing, IInvoiceStore store, IUserDialogs userDialogs)
        {
            _billing = billing;
            _store = store;
            _userDialogs = userDialogs;

            AddCommand = new AsyncRelayCommand(AddAsync);
            DeleteCommand = new AsyncRelayCommand(DeleteAsync, () => SelectedRow is not null);
            _billing.ResultUpdated += (_, _) => _ = CompareAsync();
        }

        public ObservableCollection<InvoiceRow> Rows { get; } = [];

        public InvoiceRow? SelectedRow
        {
            get => _selectedRow;
            set
            {
                if (SetProperty(ref _selectedRow, value))
                {
                    DeleteCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public DateTime? NewFrom
        {
            get => _newFrom;
            set => SetProperty(ref _newFrom, value);
        }

        public DateTime? NewTo
        {
            get => _newTo;
            set => SetProperty(ref _newTo, value);
        }

        public double? NewConsumedKwh
        {
            get => _newConsumedKwh;
            set => SetProperty(ref _newConsumedKwh, CheckNotNegative(value));
        }

        public double? NewFedKwh
        {
            get => _newFedKwh;
            set => SetProperty(ref _newFedKwh, CheckNotNegative(value));
        }

        public double? NewToPayKwh
        {
            get => _newToPayKwh;
            set => SetProperty(ref _newToPayKwh, CheckNotNegative(value));
        }

        /// <summary>
        /// Can be negative: an invoice can end with an overpayment.
        /// </summary>
        public double? NewGrossAmount
        {
            get => _newGrossAmount;
            set => SetProperty(ref _newGrossAmount, value);
        }

        public bool HasRows => Rows.Count > 0;

        public IAsyncRelayCommand AddCommand { get; }

        public IAsyncRelayCommand DeleteCommand { get; }

        public async Task LoadAsync()
        {
            try
            {
                _invoices = await Task.Run(_store.GetAllAsync);
                await CompareAsync();
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się odczytać faktur.\r\n\r\n{e.Message}");
            }
        }

        private static double? CheckNotNegative(double? value)
        {
            // The binding shows the exception message as a validation error.
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Wartość nie może być ujemna.");
            }

            return value;
        }

        private async Task AddAsync()
        {
            if (NewFrom is not DateTime from || NewTo is not DateTime to)
            {
                _userDialogs.ShowInformation("Podaj okres z faktury: pierwszy i ostatni dzień.");
                return;
            }

            if (to < from)
            {
                _userDialogs.ShowInformation("Ostatni dzień okresu jest wcześniej niż pierwszy.");
                return;
            }

            if (NewConsumedKwh is null && NewFedKwh is null && NewToPayKwh is null && NewGrossAmount is null)
            {
                _userDialogs.ShowInformation("Wpisz z faktury co najmniej jedną wartość do porównania.");
                return;
            }

            var invoice = new Invoice
            {
                From = from.Date,
                To = to.Date,
                ConsumedKwh = NewConsumedKwh,
                FedKwh = NewFedKwh,
                ToPayKwh = NewToPayKwh,
                GrossAmount = NewGrossAmount
            };

            try
            {
                invoice.Id = await Task.Run(() => _store.AddAsync(invoice));
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się zapisać faktury.\r\n\r\n{e.Message}");
                return;
            }

            _invoices = [.. _invoices.Append(invoice).OrderBy(x => x.From)];
            NewConsumedKwh = null;
            NewFedKwh = null;
            NewToPayKwh = null;
            NewGrossAmount = null;
            await CompareAsync();
        }

        private async Task DeleteAsync()
        {
            if (SelectedRow is not { } row || !_userDialogs.Confirm($"Usunąć fakturę za okres {row.PeriodText}?"))
            {
                return;
            }

            try
            {
                await Task.Run(() => _store.DeleteAsync(row.Comparison.Invoice.Id));
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się usunąć faktury.\r\n\r\n{e.Message}");
                return;
            }

            _invoices = [.. _invoices.Where(x => x.Id != row.Comparison.Invoice.Id)];
            await CompareAsync();
        }

        private async Task CompareAsync()
        {
            var requestId = ++_requestId;
            var invoices = _invoices;
            var (records, inputFor) = _billing.CreateInvoiceSnapshot();

            SuggestPeriod();

            var comparisons = await Task.Run(() => invoices.Select(x => InvoiceComparer.Compare(x, records, inputFor)).ToList());
            if (requestId != _requestId)
            {
                return;
            }

            Rows.Clear();
            foreach (var comparison in Enumerable.Reverse(comparisons))
            {
                Rows.Add(new InvoiceRow(comparison));
            }

            OnPropertyChanged(nameof(HasRows));
        }

        /// <summary>
        /// The newest settled period of the bill is the most likely period of the next invoice.
        /// </summary>
        private void SuggestPeriod()
        {
            if (NewFrom is not null || _billing.LastSettledPeriod is not { } last)
            {
                return;
            }

            NewFrom = last.Period.Start;
            NewTo = last.Period.End.AddDays(-1);
        }
    }
}
