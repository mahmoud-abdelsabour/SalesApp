using System;
using System.ComponentModel.DataAnnotations;

namespace WebApplication2.Models.ViewModels
{
    public class CustomerViewModel
    {
        public Guid Id { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredFullName")]
        [MaxLength(200)]
        public string FullName { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredPhone")]
        [MaxLength(50)]
        [RegularExpression(@"^[0-9]+$", ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "InvalidPhone")]
        public string Phone { get; set; }

        [MaxLength(200)]
        [EmailAddress(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "InvalidEmail")]
        public string Email { get; set; }

        [MaxLength(500)]
        public string Address { get; set; }

        public int InvoiceCount { get; set; }
    }
}