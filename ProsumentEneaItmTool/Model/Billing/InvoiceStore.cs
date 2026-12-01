using Microsoft.EntityFrameworkCore;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.DataBase;

namespace ProsumentEneaItmTool.Model.Billing
{
    internal interface IInvoiceStore
    {
        /// <summary>
        /// Stored invoices ordered by the start of the period.
        /// </summary>
        Task<List<Invoice>> GetAllAsync();

        /// <summary>
        /// Stores a new invoice and returns its Id.
        /// </summary>
        Task<int> AddAsync(Invoice invoice);

        Task DeleteAsync(int id);
    }

    internal class InvoiceStore : IInvoiceStore
    {
        private readonly IDbContextFactory<DataContext> _dataContextFactory;

        public InvoiceStore(IDbContextFactory<DataContext> dataContextFactory)
        {
            _dataContextFactory = dataContextFactory;
        }

        public async Task<List<Invoice>> GetAllAsync()
        {
            await using var dataContext = await _dataContextFactory.CreateDbContextAsync();

            return await dataContext.Invoices.AsNoTracking().OrderBy(x => x.From).ToListAsync();
        }

        public async Task<int> AddAsync(Invoice invoice)
        {
            await using var dataContext = await _dataContextFactory.CreateDbContextAsync();

            var copy = new Invoice
            {
                From = invoice.From.Date,
                To = invoice.To.Date,
                ConsumedKwh = invoice.ConsumedKwh,
                FedKwh = invoice.FedKwh,
                ToPayKwh = invoice.ToPayKwh,
                GrossAmount = invoice.GrossAmount
            };
            dataContext.Invoices.Add(copy);
            await dataContext.SaveChangesAsync();
            return copy.Id;
        }

        public async Task DeleteAsync(int id)
        {
            await using var dataContext = await _dataContextFactory.CreateDbContextAsync();

            await dataContext.Invoices.Where(x => x.Id == id).ExecuteDeleteAsync();
        }
    }
}
