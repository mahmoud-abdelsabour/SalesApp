using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace WebApplication2.Models.ViewModels
{
    /// <summary>A role on the Roles pages (list row and create / edit form).</summary>
    public class RoleViewModel
    {
        public Guid Id { get; set; }

        [StringLength(100)]
        public string NameEn { get; set; }

        [StringLength(100)]
        public string NameAr { get; set; }

        [StringLength(300)]
        public string Description { get; set; }

        /// <summary>Permission keys ticked on the form.</summary>
        public List<string> Selected { get; set; } = new List<string>();

        // ----- list / display only -----
        public bool IsSystem { get; set; }
        public int UserCount { get; set; }
        public int PermissionCount { get; set; }
        public bool CanChange { get; set; }
    }
}
