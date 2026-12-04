using System;
using WebApplication2.Helpers;

namespace WebApplication2.Models.Common
{
    /// <summary>
    /// Every audited table inherits this. The fields are filled automatically when changes are
    /// saved (see ModelStamper): services never set them, and "deleting" only marks the row.
    /// All times are UTC; show them with AppTime.
    /// </summary>
    public abstract class BaseModel
    {
        public Guid Id { get; set; } = SequentialGuid.NewGuid();

        public DateTime CreatedOn { get; set; }
        public Guid CreatedBy { get; set; }

        public DateTime? ModifiedOn { get; set; }
        public Guid? ModifiedBy { get; set; }

        public DateTime? DeletedOn { get; set; }
        public Guid? DeletedBy { get; set; }

        public bool IsDeleted { get; set; }
    }
}
