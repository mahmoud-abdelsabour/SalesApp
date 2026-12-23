using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WebApplication2.Helpers;
using WebApplication2.Models.Common;

namespace WebApplication2.Models.Entities
{
    [Table("Invoices")]
    public class Invoice : BaseModel
    {
        [Required]
        [MaxLength(50)]
        [Index("IX_Invoices_InvoiceNumber", IsUnique = true)]
        public string InvoiceNumber { get; set; }

        public Guid CustomerId { get; set; }

        /// <summary>The sale's date and time on the shop's clock (Egypt): it is printed, filtered and grouped by day.</summary>
        public DateTime InvoiceDate { get; set; } = AppTime.Now;

        [Column(TypeName = "decimal")]
        public decimal SubTotal { get; set; }

        [Column(TypeName = "decimal")]
        public decimal InvoiceDiscountPct { get; set; } = 0;

        [Column(TypeName = "decimal")]
        public decimal InvoiceDiscountAmt { get; set; } = 0;

        [Column(TypeName = "decimal")]
        public decimal TotalAmount { get; set; }

        /// <summary>What the customer handed over at the cashier; empty when it wasn't recorded. The change is this minus the total.</summary>
        [Column(TypeName = "decimal")]
        public decimal? AmountPaid { get; set; }

        [MaxLength(1000)]
        public string Notes { get; set; }

        [MaxLength(50)]
        public string Status { get; set; } = InvoiceStatus.Draft;

        [ForeignKey("CustomerId")]
        public virtual Customer Customer { get; set; }

        public virtual ICollection<InvoiceItem> Items { get; set; }
    }
}