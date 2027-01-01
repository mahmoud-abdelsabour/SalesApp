using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Dukkan.Data.Helpers;

namespace Dukkan.Data.Entities
{
    [Table("Invoices")]
    [Index(nameof(InvoiceNumber), Name = "IX_Invoices_InvoiceNumber", IsUnique = true)]
    public class Invoice : BaseModel
    {
        [Required]
        [MaxLength(50)]
        public string InvoiceNumber { get; set; }

        public Guid CustomerId { get; set; }

        /// <summary>The sale's date and time on the shop's clock (Egypt): it is printed, filtered and grouped by day.</summary>
        public DateTime InvoiceDate { get; set; } = AppTime.Now;

        public decimal SubTotal { get; set; }

        public decimal InvoiceDiscountPct { get; set; } = 0;

        public decimal InvoiceDiscountAmt { get; set; } = 0;

        public decimal TotalAmount { get; set; }

        /// <summary>What the customer handed over at the cashier; empty when it wasn't recorded. The change is this minus the total.</summary>
        public decimal? AmountPaid { get; set; }

        /// <summary>See PaymentMethod; empty on invoices from before it was recorded.</summary>
        [MaxLength(20)]
        public string PaymentMethod { get; set; }

        /// <summary>The shift whose drawer took the money; empty when it was sold without one.</summary>
        public Guid? ShiftId { get; set; }

        [MaxLength(1000)]
        public string Notes { get; set; }

        [MaxLength(50)]
        public string Status { get; set; } = InvoiceStatus.Draft;

        [ForeignKey("CustomerId")]
        public virtual Customer Customer { get; set; }

        [ForeignKey("ShiftId")]
        public virtual Shift Shift { get; set; }

        public virtual ICollection<InvoiceItem> Items { get; set; }
    }
}