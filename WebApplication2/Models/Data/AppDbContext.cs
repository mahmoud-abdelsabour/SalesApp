using System;
using System.Data.Entity;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EntityFramework.DynamicFilters;
using WebApplication2.Auditing;
using WebApplication2.Models.Common;
using WebApplication2.Models.Entities;
using WebApplication2.Security;

namespace WebApplication2.Models.Data
{
    public class AppDbContext : DbContext
    {
        private const string SoftDeleteFilter = "SoftDelete";
        private int includingDeleted;

        public AppDbContext() : base("name=DefaultConnection")
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<ConcurrentSession> ConcurrentSessions { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<Customer> Customers { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<InvoiceItem> InvoiceItems { get; set; }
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
            if (includingDeleted++ == 0)
                this.DisableFilter(SoftDeleteFilter);

            return new Restore(() =>
            {
                if (--includingDeleted == 0)
                    this.EnableFilter(SoftDeleteFilter);
            });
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
        public override int SaveChanges()
        {
            DiscardUnsavedAudit();
            ModelStamper.Apply(ChangeTracker, CurrentUser.Id);
            var changes = AuditTrail.Capture(this);

            if (changes.Count == 0)
                return base.SaveChanges();

            // join the caller's transaction when there is one
            using (var own = Database.CurrentTransaction == null ? Database.BeginTransaction() : null)
            {
                int saved = base.SaveChanges();

                AuditLogs.AddRange(AuditTrail.Build(this, changes));
                base.SaveChanges();

                if (own != null)
                    own.Commit();

                AuditRetention.Check();
                return saved;
            }
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(SaveChanges());
        }

        /// <summary>Stores one event row (see Audit).</summary>
        internal void WriteEvent(AuditLog entry)
        {
            AuditLogs.Add(entry);
            base.SaveChanges();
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

        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            // Soft delete: queries skip deleted rows (see IncludeDeleted)
            modelBuilder.Filter(SoftDeleteFilter, (BaseModel m) => m.IsDeleted, false);

            // Nothing is ever removed from the database, so no relationship cascades
            // Category -> Products
            modelBuilder.Entity<Product>()
                .HasRequired(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .WillCascadeOnDelete(false);

            // Invoice -> InvoiceItems
            modelBuilder.Entity<InvoiceItem>()
                .HasRequired(i => i.Invoice)
                .WithMany(inv => inv.Items)
                .HasForeignKey(i => i.InvoiceId)
                .WillCascadeOnDelete(false);

            // InvoiceItem -> Product: NO cascade (preserve history)
            modelBuilder.Entity<InvoiceItem>()
                .HasRequired(i => i.Product)
                .WithMany(p => p.InvoiceItems)
                .HasForeignKey(i => i.ProductId)
                .WillCascadeOnDelete(false);

            // Invoice -> Customer: no cascade (preserve history)
            modelBuilder.Entity<Invoice>()
                .HasRequired(i => i.Customer)
                .WithMany(c => c.Invoices)
                .HasForeignKey(i => i.CustomerId)
                .WillCascadeOnDelete(false);

            // User -> Role: a role in use can't be deleted
            modelBuilder.Entity<User>()
                .HasRequired(u => u.Role)
                .WithMany()
                .HasForeignKey(u => u.RoleId)
                .WillCascadeOnDelete(false);

            // Role -> RolePermissions
            modelBuilder.Entity<RolePermission>()
                .HasRequired(rp => rp.Role)
                .WithMany(r => r.Permissions)
                .HasForeignKey(rp => rp.RoleId)
                .WillCascadeOnDelete(false);

            // Decimal precision for all decimal columns
            modelBuilder.Entity<Product>()
                .Property(p => p.Price)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Invoice>()
                .Property(i => i.SubTotal)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Invoice>()
                .Property(i => i.InvoiceDiscountPct)
                .HasPrecision(5, 2);

            modelBuilder.Entity<Invoice>()
                .Property(i => i.InvoiceDiscountAmt)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Invoice>()
                .Property(i => i.TotalAmount)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Invoice>()
                .Property(i => i.AmountPaid)
                .HasPrecision(18, 2);

            modelBuilder.Entity<InvoiceItem>()
                .Property(i => i.UnitPrice)
                .HasPrecision(18, 2);

            modelBuilder.Entity<InvoiceItem>()
                .Property(i => i.UnitCost)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Product>()
                .Property(p => p.CostPrice)
                .HasPrecision(18, 2);

            modelBuilder.Entity<InvoiceItem>()
                .Property(i => i.DiscountPct)
                .HasPrecision(5, 2);

            modelBuilder.Entity<InvoiceItem>()
                .Property(i => i.DiscountAmt)
                .HasPrecision(18, 2);

            modelBuilder.Entity<InvoiceItem>()
                .Property(i => i.LineTotal)
                .HasPrecision(18, 2);
        }
    }
}