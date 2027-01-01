using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Dukkan.Data.Entities
{
    /// <summary>
    /// Cash that entered or left a drawer for another reason than a sale. Never changed or deleted:
    /// a mistake is put right with the opposite movement.
    /// </summary>
    [Table("CashMovements")]
    public class CashMovement : BaseModel
    {
        // the values of Type
        public const string In = "In";
        public const string Out = "Out";
        public const string Refund = "Refund";   // given back for a cancelled invoice

        public Guid ShiftId { get; set; }

        [Required]
        [MaxLength(20)]
        public string Type { get; set; }

        /// <summary>Always above zero; the type says which way it went.</summary>
        public decimal Amount { get; set; }

        [MaxLength(200)]
        public string Reason { get; set; }

        /// <summary>The cancelled invoice of a refund.</summary>
        public Guid? InvoiceId { get; set; }

        [ForeignKey("ShiftId")]
        public virtual Shift Shift { get; set; }

        [ForeignKey("InvoiceId")]
        public virtual Invoice Invoice { get; set; }
    }
}
