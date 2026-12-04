using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WebApplication2.Models.Entities
{
    /// <summary>A named set of permissions; every user has exactly one role.</summary>
    [Table("Roles")]
    public class Role
    {
        /// <summary>Ids of the ready-made roles created by the AddRoles migration.</summary>
        public const int AdministratorId = 1;
        public const int StoreManagerId = 2;
        public const int CashierId = 3;

        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(100)]
        [Index("IX_Roles_NameEn", IsUnique = true)]
        public string NameEn { get; set; }

        [Required]
        [MaxLength(100)]
        public string NameAr { get; set; }

        [MaxLength(300)]
        public string Description { get; set; }

        /// <summary>System roles (Administrator) always have every permission and can't be edited or deleted.</summary>
        public bool IsSystem { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public virtual ICollection<RolePermission> Permissions { get; set; } = new List<RolePermission>();
    }
}
