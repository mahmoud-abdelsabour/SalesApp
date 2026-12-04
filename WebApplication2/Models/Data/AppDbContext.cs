using System;
using System.Data.Entity;
using System.Threading;
using System.Threading.Tasks;
using EntityFramework.DynamicFilters;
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

        // Every save stamps who and when, and keeps "deleted" rows (see ModelStamper)
        public override int SaveChanges()
        {
            ModelStamper.Apply(ChangeTracker, CurrentUser.Id);
            return base.SaveChanges();
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            ModelStamper.Apply(ChangeTracker, CurrentUser.Id);
            return base.SaveChangesAsync(cancellationToken);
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