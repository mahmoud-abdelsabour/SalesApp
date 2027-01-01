using System;
using System.Collections.Generic;

namespace Dukkan.Services.Models
{
    /// <summary>Whether the signed-in person can sell now, for the selling screens.</summary>
    public class ShiftState
    {
        /// <summary>Their open shift, or null.</summary>
        public Guid? Id { get; set; }

        /// <summary>Egypt time.</summary>
        public DateTime? OpenedAt { get; set; }

        /// <summary>Open for so long that closing it was probably forgotten.</summary>
        public bool IsLeftOpen { get; set; }

        /// <summary>The shop doesn't allow selling without a shift, and there is none.</summary>
        public bool MustOpen { get; set; }
    }

    /// <summary>What the list of shifts is narrowed to.</summary>
    public class ShiftFilter
    {
        public const string Open = "open", Closed = "closed", Short = "short", Over = "over";

        /// <summary>Opened from / to this day (Egypt).</summary>
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public Guid? UserId { get; set; }
        public string State { get; set; }

        public bool IsEmpty
        {
            get { return !From.HasValue && !To.HasValue && !UserId.HasValue && string.IsNullOrEmpty(State); }
        }
    }

    /// <summary>A shift's amounts; the times are Egypt time.</summary>
    public class ShiftRow
    {
        public Guid Id { get; set; }
        public string Number { get; set; }
        public Guid UserId { get; set; }
        public string UserName { get; set; }
        public DateTime OpenedAt { get; set; }
        public DateTime? ClosedAt { get; set; }

        public decimal OpeningCash { get; set; }
        public decimal CashSales { get; set; }
        public decimal CardSales { get; set; }

        /// <summary>Worked out at closing; while the shift is open, as it stands now.</summary>
        public decimal Expected { get; set; }
        public decimal? Counted { get; set; }

        /// <summary>Below zero is a shortage, above zero a surplus.</summary>
        public decimal? Difference { get { return Counted - Expected; } }

        public bool IsOpen { get { return !ClosedAt.HasValue; } }
        public bool IsLeftOpen { get; set; }
    }

    public class ShiftDetails : ShiftRow
    {
        public int CashCount { get; set; }
        public int CardCount { get; set; }
        public decimal CashIn { get; set; }
        public decimal CashOut { get; set; }
        public decimal Refunds { get; set; }

        /// <summary>Filled when somebody else than its owner closed it.</summary>
        public string ClosedByName { get; set; }
        public string ClosingNote { get; set; }
        public string CorrectionNote { get; set; }

        public List<ShiftMovement> Movements { get; set; }
        public List<ShiftInvoice> Invoices { get; set; }
    }

    public class ShiftMovement
    {
        public DateTime At { get; set; }
        public string Type { get; set; }
        public decimal Amount { get; set; }
        public string Reason { get; set; }
        public Guid? InvoiceId { get; set; }
        public string InvoiceNumber { get; set; }
    }

    public class ShiftInvoice
    {
        public Guid Id { get; set; }
        public string Number { get; set; }
        public DateTime Date { get; set; }
        public decimal Total { get; set; }
        public string PaymentMethod { get; set; }
        public string Status { get; set; }
    }

    /// <summary>One person's closed shifts added up.</summary>
    public class ShiftPerson
    {
        public Guid UserId { get; set; }
        public string UserName { get; set; }
        public int Shifts { get; set; }
        public int ShortCount { get; set; }
        public decimal Shortage { get; set; }
        public decimal Surplus { get; set; }
        public decimal Net { get { return Surplus - Shortage; } }
    }

    /// <summary>A drawer that money for a cancelled invoice can come from.</summary>
    public class OpenDrawer
    {
        public Guid Id { get; set; }
        public string UserName { get; set; }
        public bool IsMine { get; set; }
    }
}
