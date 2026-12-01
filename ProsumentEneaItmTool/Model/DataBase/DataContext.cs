using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using ProsumentEneaItmTool.Domain;

namespace ProsumentEneaItmTool.Model.DataBase
{
    public class DataContext : DbContext
    {
        public DataContext(DbContextOptions<DataContext> options) : base(options)
        {
        }

        public DbSet<ImportFileRecord> ImportedRecords => Set<ImportFileRecord>();

        public DbSet<RcePrice> RcePrices => Set<RcePrice>();

        public DbSet<RcemPrice> RcemPrices => Set<RcemPrice>();

        public DbSet<BillingSettings> BillingSettings => Set<BillingSettings>();

        public DbSet<TariffPrices> TariffPrices => Set<TariffPrices>();

        public DbSet<Invoice> Invoices => Set<Invoice>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // The settings are a single row with a fixed key.
            modelBuilder.Entity<BillingSettings>().Property(x => x.Id).ValueGeneratedNever();
            modelBuilder.Entity<Invoice>().Ignore(x => x.End);
        }
    }

    /// <summary>
    /// Used by EF Core tools (dotnet ef migrations).
    /// </summary>
    internal class DataContextDesignTimeFactory : IDesignTimeDbContextFactory<DataContext>
    {
        public DataContext CreateDbContext(string[] args)
        {
            var options = new DbContextOptionsBuilder<DataContext>()
                .UseSqlite($"Data Source={DataBaseLocation.FileName}")
                .Options;

            return new DataContext(options);
        }
    }
}
