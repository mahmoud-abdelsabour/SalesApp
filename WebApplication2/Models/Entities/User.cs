using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WebApplication2.Models.Common;

namespace WebApplication2.Models.Entities
{
    [Table("Users")]
    public class User : BaseModel
    {
        [Required]
        [MaxLength(100)]
        public string Username { get; set; }

        [Required]
        [MaxLength(500)]
        public string PasswordEncrypted { get; set; }

        [Required]
        [MaxLength(200)]
        public string FullName { get; set; }

        [MaxLength(200)]
        public string Email { get; set; }

        public bool IsActive { get; set; } = true;

        /// <summary>The user's role; decides which pages and actions they can use.</summary>
        public Guid RoleId { get; set; }

        public virtual Role Role { get; set; }
    }
}