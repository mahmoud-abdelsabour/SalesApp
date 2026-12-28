using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Dukkan.Services.Models
{
    public class ProductViewModel
    {
        public Guid Id { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredNameEn")]
        [MaxLength(200)]
        public string NameEn { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredNameAr")]
        [MaxLength(200)]
        public string NameAr { get; set; }

        /// <summary>Left empty, the app makes one (the rules are in BarcodeHelper).</summary>
        public string Barcode { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredCategory")]
        public Guid? CategoryId { get; set; }

        public string CategoryName { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredPrice")]
        [Range(0.01, 9999999, ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "InvalidPrice")]
        public decimal Price { get; set; }

        [Range(0, 9999999, ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "InvalidCostPrice")]
        public decimal CostPrice { get; set; }

        [Range(0, 999999, ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "InvalidStock")]
        public int StockQuantity { get; set; }

        [MaxLength(500)]
        public string Description { get; set; }

        public IEnumerable<Option> Categories { get; set; }
    }
}