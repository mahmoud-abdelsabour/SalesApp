using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WebApplication2.Models.Common;

namespace WebApplication2.Models.Entities
{
    /// <summary>A named set of permissions; every user has exactly one role.</summary>
    [Table("Roles")]
    public class Role : BaseModel
    {
        [Required]
        [MaxLength(100)]
        public string NameEn { get; set; }

        [Required]
        [MaxLength(100)]
        public string NameAr { get; set; }

        [MaxLength(300)]
        public string Description { get; set; }

        /// <summary>System roles (Administrator) always have every permission and can't be edited or deleted.</summary>
        public bool IsSystem { get; set; }

        public virtual ICollection<RolePermission> Permissions { get; set; } = new List<RolePermission>();
    }
}
