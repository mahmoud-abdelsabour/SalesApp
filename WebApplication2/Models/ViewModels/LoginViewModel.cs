using System.ComponentModel.DataAnnotations;

namespace WebApplication2.Models.ViewModels
{
    public class LoginViewModel
    {
        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredUsername")]
        [MaxLength(100)]
        public string Username { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.Labels), ErrorMessageResourceName = "RequiredPassword")]
        [MaxLength(200)]
        [DataType(DataType.Password)]
        public string Password { get; set; }

        // True when the user confirmed ending their other active session
        public bool TakeOver { get; set; }
    }
}