using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Web.Mvc;

namespace WebApplication2.Models.ViewModels
{
    public class UserViewModel
    {
        public Guid Id { get; set; }

        [Required(ErrorMessage = "Username is required")]
        [MaxLength(100)]
        public string Username { get; set; }

        [Required(ErrorMessage = "Full name is required")]
        [MaxLength(200)]
        public string FullName { get; set; }

        [MaxLength(200)]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        public string Email { get; set; }

        public string Password { get; set; }

        public bool IsActive { get; set; } = true;

        /// <summary>The user's role (validated by the service; not posted when editing yourself).</summary>
        public Guid? RoleId { get; set; }

        // ----- display only -----
        public string RoleName { get; set; }
        public bool IsAdministrator { get; set; }
        public bool IsSelf { get; set; }
        public bool CanManage { get; set; }
        public IEnumerable<SelectListItem> RoleOptions { get; set; }
    }

    public class ResetPasswordViewModel
    {
        public Guid Id { get; set; }

        public string Username { get; set; }

        [Required(ErrorMessage = "New password is required")]
        [MaxLength(200)]
        [MinLength(6, ErrorMessage = "Password must be at least 6 characters")]
        public string NewPassword { get; set; }
    }
}