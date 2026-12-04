using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WebApplication2.Models.Entities
{
    /// <summary>One permission granted to a role. The keys are defined in Security/Permissions.cs.</summary>
    [Table("RolePermissions")]
    public class RolePermission
    {
        [Key, Column(Order = 0)]
        public int RoleId { get; set; }

        [Key, Column(Order = 1)]
        [MaxLength(100)]
        public string Permission { get; set; }

        public virtual Role Role { get; set; }
    }
}
