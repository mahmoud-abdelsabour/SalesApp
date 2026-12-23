using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Web.Mvc;

namespace WebApplication2.Models.ViewModels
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

        public IEnumerable<SelectListItem> Categories { get; set; }
    }
}