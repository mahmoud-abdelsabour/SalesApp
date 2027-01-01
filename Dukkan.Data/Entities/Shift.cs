using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Dukkan.Data.Entities
{
    /// <summary>
    /// One person's time at their own cash drawer, from counting the opening cash to counting it again at the end.
    /// It opens when the row is created (CreatedOn) and is open until ClosedOn is set. Shifts are never deleted.
    /// </summary>
    [Table("Shifts")]
    public class Shift : BaseModel
    {
        [Required]
        [MaxLength(50)]
        public string ShiftNumber { get; set; }

        /// <summary>Whose drawer it is.</summary>
        public Guid UserId { get; set; }

        /// <summary>The cash counted in the drawer before the first sale.</summary>
        public decimal OpeningCash { get; set; }

        /// <summary>UTC, like every time stamp.</summary>
        public DateTime? ClosedOn { get; set; }

        /// <summary>Whoever closed it: its owner, or a manager when it was left open.</summary>
        public Guid? ClosedBy { get; set; }

        /// <summary>What should have been in the drawer, worked out at closing.</summary>
        public decimal? ExpectedCash { get; set; }

        /// <summary>What was in the drawer. Less than expected is a shortage, more is a surplus.</summary>
        public decimal? CountedCash { get; set; }

        [MaxLength(500)]
        public string ClosingNote { get; set; }

        /// <summary>Why a manager changed the amounts after closing.</summary>
        [MaxLength(500)]
        public string CorrectionNote { get; set; }

        [ForeignKey("UserId")]
        public virtual User User { get; set; }

        public virtual ICollection<CashMovement> Movements { get; set; }
    }
}
