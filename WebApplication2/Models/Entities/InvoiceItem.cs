using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WebApplication2.Models.Common;

namespace WebApplication2.Models.Entities
{
    [Table("InvoiceItems")]
    public class InvoiceItem : BaseModel
    {
        public Guid InvoiceId { get; set; }

        public Guid ProductId { get; set; }

        [Required]
        [MaxLength(200)]
        public string ProductName { get; set; }

        [Column(TypeName = "decimal")]
        public decimal UnitPrice { get; set; }

        /// <summary>The product's cost per unit when it was sold (kept so later cost changes don't rewrite old profit).</summary>
        [Column(TypeName = "decimal")]
        public decimal UnitCost { get; set; } = 0;

        public int Quantity { get; set; }

        [Column(TypeName = "decimal")]
        public decimal DiscountPct { get; set; } = 0;

        [Column(TypeName = "decimal")]
        public decimal DiscountAmt { get; set; } = 0;

        [Column(TypeName = "decimal")]
        public decimal LineTotal { get; set; }

        [ForeignKey("InvoiceId")]
        public virtual Invoice Invoice { get; set; }

        [ForeignKey("ProductId")]
        public virtual Product Product { get; set; }
    }
}