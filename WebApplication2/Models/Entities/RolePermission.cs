using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WebApplication2.Models.Common;

namespace WebApplication2.Models.Entities
{
    /// <summary>One permission granted to a role. The keys are defined in Security/Permissions.cs.</summary>
    [Table("RolePermissions")]
    public class RolePermission : BaseModel
    {
        public Guid RoleId { get; set; }

        [Required]
        [MaxLength(100)]
        public string Permission { get; set; }

        public virtual Role Role { get; set; }
    }
}
