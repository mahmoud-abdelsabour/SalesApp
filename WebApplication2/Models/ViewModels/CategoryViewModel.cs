using System;
using System.ComponentModel.DataAnnotations;

namespace WebApplication2.Models.ViewModels
{
    public class CategoryViewModel
    {
        public Guid Id { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredNameEn")]
        [MaxLength(200)]
        public string NameEn { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredNameAr")]
        [MaxLength(200)]
        public string NameAr { get; set; }

        [MaxLength(500)]
        public string Description { get; set; }

        public int ProductCount { get; set; }
    }
}