using System.ComponentModel.DataAnnotations;
using Dukkan.Services.Resources;

namespace Dukkan.Web.Models
{
    public class LoginViewModel
    {
        [Required(ErrorMessageResourceType = typeof(Labels), ErrorMessageResourceName = "RequiredUsername")]
        [MaxLength(100)]
        public string Username { get; set; }

        [Required(ErrorMessageResourceType = typeof(Labels), ErrorMessageResourceName = "RequiredPassword")]
        [MaxLength(200)]
        [DataType(DataType.Password)]
        public string Password { get; set; }

        // True when the user confirmed ending their other active session
        public bool TakeOver { get; set; }
    }
}