using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Dukkan.Data.Entities
{
    [Table("Products")]
    public class Product : BaseModel
    {
        [Required]
        [MaxLength(200)]
        public string NameEn { get; set; }

        [Required]
        [MaxLength(200)]
        public string NameAr { get; set; }

        /// <summary>The code printed on the product, or one the app made; empty for products from before barcodes.</summary>
        [MaxLength(50)]
        public string Barcode { get; set; }

        public Guid CategoryId { get; set; }

        [Required]
        public decimal Price { get; set; }

        /// <summary>What one unit costs the business (used by the profit report).</summary>
        public decimal CostPrice { get; set; } = 0;

        public int StockQuantity { get; set; } = 0;

        [MaxLength(500)]
        public string Description { get; set; }

        [Timestamp]
        public byte[] RowVersion { get; set; }

        [ForeignKey("CategoryId")]
        public virtual Category Category { get; set; }

        public virtual ICollection<InvoiceItem> InvoiceItems { get; set; }
    }
}