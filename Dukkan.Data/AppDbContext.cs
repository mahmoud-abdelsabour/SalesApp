using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Dukkan.Data.Auditing;
using Dukkan.Data.Entities;
using Dukkan.Data.Security;

namespace Dukkan.Data
{
    public class AppDbContext : DbContext
    {
        private int includingDeleted;

        static AppDbContext()
        {
            // a price typed as 12.345 is saved as 12.34: extra decimals are cut off, not rounded
            AppContext.SetSwitch("Switch.Microsoft.Data.SqlClient.TruncateScaledDecimal", true);
        }

        protected override void OnConfiguring(DbContextOptionsBuilder options)
        {
            options.UseSqlServer(AppHost.ConnectionString)
                .UseSeeding((db, _) => StartingData.Add((AppDbContext)db));   // after every Update-Database
        }

        public DbSet<User> Users { get; set; }
        public DbSet<ConcurrentSession> ConcurrentSessions { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<Customer> Customers { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<InvoiceItem> InvoiceItems { get; set; }
        public DbSet<Shift> Shifts { get; set; }
        public DbSet<CashMovement> CashMovements { get; set; }
        public DbSet<AppSetting> AppSettings { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }

        /// <summary>
        /// Deleted rows are hidden from every query. Inside this block they are visible again, for reading
        /// history: an old invoice must still show the name of a customer or product deleted since.
        /// Queries in the block that must not count deleted rows have to say so (!x.IsDeleted).
        /// </summary>
        public IDisposable IncludeDeleted()
        {
            includingDeleted++;
            return new Restore(() => includingDeleted--);
        }

        // read again by every query (see OnModelCreating)
        private bool ShowsDeleted
        {
            get { return includingDeleted > 0; }
        }

        private sealed class Restore : IDisposable
        {
            private Action action;

            public Restore(Action action)
            {
                this.action = action;
            }

            public void Dispose()
            {
                var run = action;
                action = null;
                if (run != null) run();
            }
        }

        /// <summary>
        /// Every save stamps who and when, keeps "deleted" rows (see ModelStamper) and writes the audit
        /// log (see AuditTrail) in the same transaction: a change is never saved without its record.
        /// </summary>
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            DiscardUnsavedAudit();
            ModelStamper.Apply(ChangeTracker, CurrentUser.Id);
            var changes = AuditTrail.Capture(this);

            if (changes.Count == 0)
                return Save(acceptAllChangesOnSuccess);

            // join the caller's transaction when there is one
            using (var own = Database.CurrentTransaction == null ? Database.BeginTransaction() : null)
            {
                int saved = Save(true);   // or the second save would add the same records again

                AuditLogs.AddRange(AuditTrail.Build(this, changes));
                Save(acceptAllChangesOnSuccess);

                if (own != null)
                    own.Commit();

                AuditRetention.Check();
                return saved;
            }
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default(CancellationToken))
        {
            return Task.FromResult(SaveChanges(acceptAllChangesOnSuccess));
        }

        // Nothing breaks the rules written on the entities ([Required], [MaxLength]), whichever page or tool it came from
        private int Save(bool acceptAllChangesOnSuccess)
        {
            var errors = ChangeTracker.Entries()
                .Where(e => e.State == EntityState.Added || e.State == EntityState.Modified)
                .SelectMany(e => EntityValidationException.Check(e.Entity))
                .ToList();
            if (errors.Count > 0)
                throw new EntityValidationException(errors);

            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        /// <summary>Stores one event row (see Audit).</summary>
        internal void WriteEvent(AuditLog entry)
        {
            AuditLogs.Add(entry);
            Save(true);
            AuditRetention.Check();
        }

        // The log is only ever added to (old rows leave it through AuditRetention). Rows left over from a failed save are dropped and rebuilt,
        // so a retried save isn't logged twice.
        private void DiscardUnsavedAudit()
        {
            foreach (var entry in ChangeTracker.Entries<AuditLog>().ToList())
            {
                if (entry.State == EntityState.Added)
                    entry.State = EntityState.Detached;
                else if (entry.State != EntityState.Unchanged)
                    throw new InvalidOperationException("The audit log can't be changed or deleted.");
            }
        }

        // ---------- the tables ----------

        protected override void ConfigureConventions(ModelConfigurationBuilder conventions)
        {
            conventions.Properties<DateTime>().HaveColumnType("datetime");
            conventions.Properties<decimal>().HavePrecision(18, 2);   // money; percentages are set below
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Nothing is ever removed from the database, so no relationship cascades (only a user's sessions are really deleted)
            // Category -> Products
            modelBuilder.Entity<Product>()
                .HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            // Invoice -> InvoiceItems
            modelBuilder.Entity<InvoiceItem>()
                .HasOne(i => i.Invoice)
                .WithMany(inv => inv.Items)
                .HasForeignKey(i => i.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);

            // InvoiceItem -> Product: NO cascade (preserve history)
            modelBuilder.Entity<InvoiceItem>()
                .HasOne(i => i.Product)
                .WithMany(p => p.InvoiceItems)
                .HasForeignKey(i => i.ProductId)
                .OnDelete(DeleteBehavior.Restrict);

            // Invoice -> Customer: no cascade (preserve history)
            modelBuilder.Entity<Invoice>()
                .HasOne(i => i.Customer)
                .WithMany(c => c.Invoices)
                .HasForeignKey(i => i.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            // Shift -> its person, sales and cash movements
            modelBuilder.Entity<Shift>()
                .HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Invoice>()
                .HasOne(i => i.Shift)
                .WithMany()
                .HasForeignKey(i => i.ShiftId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<CashMovement>()
                .HasOne(m => m.Shift)
                .WithMany(s => s.Movements)
                .HasForeignKey(m => m.ShiftId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<CashMovement>()
                .HasOne(m => m.Invoice)
                .WithMany()
                .HasForeignKey(m => m.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);

            // User -> Role: a role in use can't be deleted
            modelBuilder.Entity<User>()
                .HasOne(u => u.Role)
                .WithMany()
                .HasForeignKey(u => u.RoleId)
                .OnDelete(DeleteBehavior.Restrict);

            // Role -> RolePermissions
            modelBuilder.Entity<RolePermission>()
                .HasOne(rp => rp.Role)
                .WithMany(r => r.Permissions)
                .HasForeignKey(rp => rp.RoleId)
                .OnDelete(DeleteBehavior.Restrict);

            // User -> ConcurrentSessions
            modelBuilder.Entity<ConcurrentSession>()
                .HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Percentages
            modelBuilder.Entity<Invoice>().Property(i => i.InvoiceDiscountPct).HasPrecision(5, 2);
            modelBuilder.Entity<InvoiceItem>().Property(i => i.DiscountPct).HasPrecision(5, 2);

            // Rejects two people changing the same product at once
            modelBuilder.Entity<Product>().Property(p => p.RowVersion).IsRequired();

            // No two live records may share these; a deleted record's name, phone or barcode is free again
            const string live = "[IsDeleted] = 0";
            modelBuilder.Entity<User>().HasIndex(u => u.Username, "UX_Users_Username").IsUnique().HasFilter(live);
            modelBuilder.Entity<Role>().HasIndex(r => r.NameEn, "UX_Roles_NameEn").IsUnique().HasFilter(live);
            modelBuilder.Entity<Role>().HasIndex(r => r.NameAr, "UX_Roles_NameAr").IsUnique().HasFilter(live);
            modelBuilder.Entity<RolePermission>().HasIndex(p => new { p.RoleId, p.Permission }, "UX_RolePermissions_RoleId_Permission").IsUnique().HasFilter(live);
            modelBuilder.Entity<Category>().HasIndex(c => c.NameEn, "UX_Categories_NameEn").IsUnique().HasFilter(live);
            modelBuilder.Entity<Customer>().HasIndex(c => c.Phone, "UX_Customers_Phone").IsUnique().HasFilter(live);
            modelBuilder.Entity<Product>().HasIndex(p => p.Barcode, "UX_Products_Barcode").IsUnique().HasFilter(live + " AND [Barcode] IS NOT NULL");
            modelBuilder.Entity<Shift>().HasIndex(s => s.ShiftNumber, "UX_Shifts_ShiftNumber").IsUnique();   // a number is never reused
            modelBuilder.Entity<Shift>().HasIndex(s => s.UserId, "UX_Shifts_UserId_Open").IsUnique().HasFilter(live + " AND [ClosedOn] IS NULL");   // one open shift each
            modelBuilder.Entity<AppSetting>().HasIndex(s => s.Key, "UX_AppSettings_Key").IsUnique().HasFilter(live);

            var hideDeleted = GetType().GetMethod(nameof(HideDeleted), BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var table in modelBuilder.Model.GetEntityTypes().ToList())
            {
                // the app gives every record its id, so a new one isn't mistaken for an existing one
                var key = table.FindPrimaryKey();
                key.Properties.Single().ValueGenerated = ValueGenerated.Never;

                NameKeysAndLinks(table, key);

                if (typeof(BaseModel).IsAssignableFrom(table.ClrType))
                    hideDeleted.MakeGenericMethod(table.ClrType).Invoke(this, new object[] { modelBuilder });
            }
        }

        // Soft delete: queries skip deleted rows (see IncludeDeleted)
        private void HideDeleted<T>(ModelBuilder modelBuilder) where T : BaseModel
        {
            modelBuilder.Entity<T>().HasQueryFilter(e => ShowsDeleted || !e.IsDeleted);
        }

        // The names existing databases have (they come from Entity Framework 6), so a later migration can find and change them
        private static void NameKeysAndLinks(IMutableEntityType table, IMutableKey key)
        {
            key.SetName("PK_dbo." + table.GetTableName());

            foreach (var link in table.GetForeignKeys())
            {
                string column = link.Properties.Single().Name;
                link.SetConstraintName("FK_dbo." + table.GetTableName() + "_dbo." + link.PrincipalEntityType.GetTableName() + "_" + column);

                var index = table.FindIndex(link.Properties) ?? table.AddIndex(link.Properties);
                index.SetDatabaseName("IX_" + column);
            }
        }
    }
}
