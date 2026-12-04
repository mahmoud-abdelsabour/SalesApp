using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WebApplication2.Models.Common;

namespace WebApplication2.Models.Entities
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

        public Guid CategoryId { get; set; }

        [Required]
        [Column(TypeName = "decimal")]
        public decimal Price { get; set; }

        /// <summary>What one unit costs the business (used by the profit report).</summary>
        [Column(TypeName = "decimal")]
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