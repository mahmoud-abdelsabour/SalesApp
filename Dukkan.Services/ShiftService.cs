using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Dukkan.Data;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Data.Security;
using Dukkan.Services.Common;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;

namespace Dukkan.Services
{
    /// <summary>
    /// Cashier shifts. What should be in a drawer: the opening cash + cash sales + cash put in - cash taken out
    /// - cash given back for cancelled invoices. Card sales never touch the drawer.
    /// </summary>
    public class ShiftService
    {
        public const int PageSize = 20;
        public const int LeftOpenHours = 16;
        private const decimal MaxCash = 9999999;   // more than this is a slip (or a scanned barcode)

        private readonly AppDbContext db;

        public ShiftService(AppDbContext db)
        {
            this.db = db;
        }

        // ---------- the signed-in person's own shift ----------

        public ShiftState GetState()
        {
            var userId = CurrentUser.Id;
            var open = db.Shifts.Where(s => s.UserId == userId && s.ClosedOn == null).Select(s => new { s.Id, s.CreatedOn }).FirstOrDefault();
            if (open == null)
                return new ShiftState { MustOpen = IsRequired() };

            return new ShiftState { Id = open.Id, OpenedAt = AppTime.ToLocal(open.CreatedOn), IsLeftOpen = IsLeftOpen(open.CreatedOn) };
        }

        /// <summary>
        /// The signed-in person's open shift for a sale, or an error when the shop requires one. Call it inside the
        /// sale's transaction: the shift can't be closed until the sale is finished, so no sale is missing from the count.
        /// </summary>
        public ServiceResult<Guid?> TakeForSale()
        {
            var userId = CurrentUser.Id;
            var id = db.Shifts
                .FromSqlInterpolated($"SELECT * FROM Shifts WITH (UPDLOCK) WHERE UserId = {userId} AND ClosedOn IS NULL")
                .Select(s => (Guid?)s.Id)
                .SingleOrDefault();

            if (id == null && IsRequired())
                return ServiceResult<Guid?>.Fail(LanguageHelper.T("Open your shift before selling.", "افتح ورديتك قبل البيع."));

            return ServiceResult<Guid?>.Ok(id);
        }

        /// <summary>Is a shift still open? Inside a transaction it then stays open until the transaction ends.</summary>
        public bool HoldOpen(Guid id)
        {
            return db.Shifts
                .FromSqlInterpolated($"SELECT * FROM Shifts WITH (UPDLOCK) WHERE Id = {id}")
                .Any(s => s.ClosedOn == null);
        }

        // nobody is signed in when a tool sells, so there is no drawer to ask for
        private bool IsRequired()
        {
            return CurrentUser.Id != CurrentUser.SystemId && new SettingsService(db).GetRequireShift();
        }

        public ServiceResult Open(decimal? openingCash)
        {
            if (!IsCash(openingCash))
                return ServiceResult.Fail(LanguageHelper.T("Enter the cash in the drawer (0 if it is empty).", "أدخل النقدية الموجودة في الدرج (0 إذا كان فارغاً)."));

            var userId = CurrentUser.Id;
            if (db.Shifts.Any(s => s.UserId == userId && s.ClosedOn == null))
                return AlreadyOpen();

            var shift = new Shift { UserId = userId, OpeningCash = Money(openingCash.Value) };
            db.Shifts.Add(shift);

            for (int attempt = 1; ; attempt++)
            {
                shift.ShiftNumber = NextNumber();
                try
                {
                    db.SaveChanges();
                    return ServiceResult.Ok(LanguageHelper.T("Shift opened.", "تم فتح الوردية."));
                }
                catch (DbUpdateException ex) when (DatabaseErrors.IsDuplicateKey(ex))
                {
                    // opened twice at once (a double click), or somebody else took the number a moment ago
                    if (attempt == 5 || db.Shifts.Any(s => s.UserId == userId && s.ClosedOn == null))
                        return AlreadyOpen();
                }
            }
        }

        private static ServiceResult AlreadyOpen()
        {
            return ServiceResult.Fail(LanguageHelper.T("Your shift is already open.", "ورديتك مفتوحة بالفعل."));
        }

        private string NextNumber()
        {
            string prefix = "SH-" + AppTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-";
            string last;
            using (db.IncludeDeleted())
                last = db.Shifts.Where(s => s.ShiftNumber.StartsWith(prefix)).Max(s => s.ShiftNumber);

            int number = last == null ? 0 : int.Parse(last.Substring(prefix.Length), CultureInfo.InvariantCulture);
            return prefix + (number + 1).ToString("D4", CultureInfo.InvariantCulture);
        }

        /// <summary>Cash put into or taken out of the signed-in person's own drawer.</summary>
        public ServiceResult Move(string type, decimal? amount, string reason)
        {
            if (type != CashMovement.In && type != CashMovement.Out)
                return ServiceResult.Fail(LanguageHelper.T("Choose cash in or cash out.", "اختر إضافة نقدية أو سحب نقدية."));
            if (!IsCash(amount) || Money(amount.Value) == 0)
                return ServiceResult.Fail(LanguageHelper.T("Enter an amount above zero.", "أدخل مبلغاً أكبر من صفر."));

            reason = (reason ?? "").Trim();
            if (reason.Length == 0 || reason.Length > 200)
                return ServiceResult.Fail(LanguageHelper.T("Write the reason (up to 200 letters).", "اكتب السبب (حتى 200 حرف)."));

            using (var transaction = db.Database.BeginTransaction())
            {
                var state = GetState();
                if (!state.Id.HasValue || !HoldOpen(state.Id.Value))
                    return ServiceResult.Fail(LanguageHelper.T("You have no open shift.", "ليس لديك وردية مفتوحة."));

                db.CashMovements.Add(new CashMovement { ShiftId = state.Id.Value, Type = type, Amount = Money(amount.Value), Reason = reason });
                db.SaveChanges();
                transaction.Commit();
            }

            return ServiceResult.Ok(type == CashMovement.In
                ? LanguageHelper.T("Cash in recorded.", "تم تسجيل إضافة النقدية.")
                : LanguageHelper.T("Cash out recorded.", "تم تسجيل سحب النقدية."));
        }

        /// <summary>
        /// The drawer that the money of a cancelled invoice leaves, or null. Those who manage shifts choose it
        /// (null: it didn't come from a drawer); everybody else gives it from their own.
        /// </summary>
        public ServiceResult<Guid?> DrawerForRefund(Guid invoiceId, Guid? chosen, bool mayChoose)
        {
            if (mayChoose)
                return ServiceResult<Guid?>.Ok(chosen);

            var own = GetState();
            if (own.MustOpen && db.Invoices.Any(i => i.Id == invoiceId && i.PaymentMethod != PaymentMethod.Card && i.TotalAmount > 0 && i.Status != InvoiceStatus.Cancelled))
                return ServiceResult<Guid?>.Fail(LanguageHelper.T("Open your shift first: the money is given back from your drawer.", "افتح ورديتك أولاً: المبلغ يُرد من درجك."));

            return ServiceResult<Guid?>.Ok(own.Id);
        }

        // ---------- closing and correcting ----------

        /// <summary>Closes a shift with the cash that was counted. Closing somebody else's needs a note.</summary>
        public ServiceResult Close(Guid id, decimal? counted, string note)
        {
            if (!IsCash(counted))
                return ServiceResult.Fail(LanguageHelper.T("Enter the cash you counted (0 if the drawer is empty).", "أدخل النقدية التي عددتها (0 إذا كان الدرج فارغاً)."));

            note = Trimmed(note);
            if (note != null && note.Length > 500)
                return NoteTooLong();

            using (var transaction = db.Database.BeginTransaction())
            {
                if (!HoldOpen(id))
                    return ServiceResult.Fail(LanguageHelper.T("This shift is already closed.", "هذه الوردية مغلقة بالفعل."));

                var shift = db.Shifts.Single(s => s.Id == id);
                if (shift.UserId != CurrentUser.Id && note == null)
                    return ServiceResult.Fail(LanguageHelper.T("Write why you are closing this shift.", "اكتب سبب إغلاقك لهذه الوردية."));

                shift.ExpectedCash = shift.OpeningCash + Flow(id);
                shift.CountedCash = Money(counted.Value);
                shift.ClosingNote = note;
                shift.ClosedOn = AppTime.UtcNow;
                shift.ClosedBy = CurrentUser.Id;
                db.SaveChanges();
                transaction.Commit();
            }

            return ServiceResult.Ok(LanguageHelper.T("Shift closed.", "تم إغلاق الوردية."));
        }

        /// <summary>Puts a wrongly typed amount of a closed shift right; the activity log keeps the old one.</summary>
        public ServiceResult Correct(Guid id, decimal? openingCash, decimal? counted, string note)
        {
            if (!IsCash(openingCash) || !IsCash(counted))
                return ServiceResult.Fail(LanguageHelper.T("Enter both amounts.", "أدخل المبلغين."));

            note = Trimmed(note);
            if (note == null)
                return ServiceResult.Fail(LanguageHelper.T("Write the reason for the correction.", "اكتب سبب التصحيح."));
            if (note.Length > 500)
                return NoteTooLong();

            var shift = db.Shifts.FirstOrDefault(s => s.Id == id);
            if (shift == null || !shift.ClosedOn.HasValue)
                return ServiceResult.Fail(LanguageHelper.T("Only a closed shift can be corrected.", "لا يمكن تصحيح إلا وردية مغلقة."));

            decimal opening = Money(openingCash.Value), count = Money(counted.Value);
            if (opening == shift.OpeningCash && count == shift.CountedCash)
                return ServiceResult.Fail(LanguageHelper.T("Nothing was changed.", "لم يتغير شيء."));

            shift.ExpectedCash += opening - shift.OpeningCash;
            shift.OpeningCash = opening;
            shift.CountedCash = count;
            shift.CorrectionNote = note;
            db.SaveChanges();
            return ServiceResult.Ok(LanguageHelper.T("Shift corrected.", "تم تصحيح الوردية."));
        }

        private static ServiceResult NoteTooLong()
        {
            return ServiceResult.Fail(LanguageHelper.T("The note is too long (up to 500 letters).", "الملاحظة طويلة جداً (حتى 500 حرف)."));
        }

        // what came into the drawer since it was opened, less what left it
        private decimal Flow(Guid id)
        {
            decimal sales = db.Invoices.Where(i => i.ShiftId == id && i.PaymentMethod == PaymentMethod.Cash).Sum(i => i.TotalAmount);
            decimal moved = db.CashMovements.Where(m => m.ShiftId == id).Sum(m => m.Type == CashMovement.In ? m.Amount : -m.Amount);
            return sales + moved;
        }

        // ---------- reading ----------

        /// <summary>Whose shift it is, or null when there is no such shift.</summary>
        public Guid? GetOwner(Guid id)
        {
            return db.Shifts.Where(s => s.Id == id).Select(s => (Guid?)s.UserId).FirstOrDefault();
        }

        /// <summary>One shift with its sales and movements, or null.</summary>
        public ShiftDetails GetDetails(Guid id)
        {
            var shift = Rows(db.Shifts.Where(s => s.Id == id)).FirstOrDefault();
            if (shift == null)
                return null;

            var more = db.Shifts.Where(s => s.Id == id).Select(s => new
            {
                s.ClosingNote, s.CorrectionNote,
                ClosedBy = db.Users.Where(u => u.Id == s.ClosedBy && u.Id != s.UserId).Select(u => u.FullName).FirstOrDefault()
            }).Single();

            var movements = db.CashMovements.Where(m => m.ShiftId == id).OrderBy(m => m.CreatedOn).ThenBy(m => m.Id)
                .Select(m => new ShiftMovement { At = m.CreatedOn, Type = m.Type, Amount = m.Amount, Reason = m.Reason, InvoiceId = m.InvoiceId, InvoiceNumber = m.Invoice.InvoiceNumber })
                .ToList();
            movements.ForEach(m => m.At = AppTime.ToLocal(m.At));

            var invoices = db.Invoices.Where(i => i.ShiftId == id).OrderBy(i => i.InvoiceNumber)
                .Select(i => new ShiftInvoice { Id = i.Id, Number = i.InvoiceNumber, Date = i.InvoiceDate, Total = i.TotalAmount, PaymentMethod = i.PaymentMethod, Status = i.Status })
                .ToList();

            return new ShiftDetails
            {
                Id = shift.Id, Number = shift.Number, UserId = shift.UserId, UserName = shift.UserName, OpenedAt = shift.OpenedAt, ClosedAt = shift.ClosedAt, IsLeftOpen = shift.IsLeftOpen,
                OpeningCash = shift.OpeningCash, CashSales = shift.CashSales, CardSales = shift.CardSales, Expected = shift.Expected, Counted = shift.Counted,
                CashCount = invoices.Count(i => i.PaymentMethod == PaymentMethod.Cash), CardCount = invoices.Count(i => i.PaymentMethod == PaymentMethod.Card),
                CashIn = movements.Where(m => m.Type == CashMovement.In).Sum(m => m.Amount),
                CashOut = movements.Where(m => m.Type == CashMovement.Out).Sum(m => m.Amount),
                Refunds = movements.Where(m => m.Type == CashMovement.Refund).Sum(m => m.Amount),
                ClosedByName = more.ClosedBy, ClosingNote = more.ClosingNote, CorrectionNote = more.CorrectionNote,
                Movements = movements, Invoices = invoices
            };
        }

        /// <summary>The signed-in person's last closed shift, or null.</summary>
        public ShiftRow GetMyLast()
        {
            var userId = CurrentUser.Id;
            return Rows(db.Shifts.Where(s => s.UserId == userId && s.ClosedOn != null).OrderByDescending(s => s.CreatedOn).Take(1)).FirstOrDefault();
        }

        public PagedResult<ShiftRow> GetPage(int page, ShiftFilter filter)
        {
            return PagedResult<Shift>.Create(Filter(filter).OrderByDescending(s => s.CreatedOn).ThenBy(s => s.Id), page, PageSize, clampToLastPage: true)
                .Map(shifts =>
                {
                    var ids = shifts.Select(s => s.Id).ToList();
                    return Rows(db.Shifts.Where(s => ids.Contains(s.Id)).OrderByDescending(s => s.CreatedOn).ThenBy(s => s.Id));
                });
        }

        /// <summary>Shortages and surpluses per person, over the closed shifts the filter allows; the largest shortage first.</summary>
        public List<ShiftPerson> GetPeople(ShiftFilter filter)
        {
            return Filter(filter).Where(s => s.ClosedOn != null)
                .Select(s => new { s.UserId, s.User.FullName, Difference = (s.CountedCash - s.ExpectedCash) ?? 0 })
                .ToList()
                .GroupBy(s => new { s.UserId, s.FullName })
                .Select(g => new ShiftPerson
                {
                    UserId = g.Key.UserId, UserName = g.Key.FullName, Shifts = g.Count(), ShortCount = g.Count(s => s.Difference < 0),
                    Shortage = -g.Where(s => s.Difference < 0).Sum(s => s.Difference), Surplus = g.Where(s => s.Difference > 0).Sum(s => s.Difference)
                })
                .OrderByDescending(p => p.Shortage).ThenBy(p => p.UserName)
                .ToList();
        }

        /// <summary>Everyone who ever had a shift, for the filter.</summary>
        public List<Option> GetPeopleOptions()
        {
            return db.Users.Where(u => db.Shifts.Any(s => s.UserId == u.Id)).OrderBy(u => u.FullName)
                .Select(u => new Option { Value = u.Id.ToString(), Text = u.FullName }).ToList();
        }

        /// <summary>The open drawers a refund may come from: one's own, and everybody's for those who manage shifts.</summary>
        public List<OpenDrawer> GetOpenDrawers(bool everybodys)
        {
            var userId = CurrentUser.Id;
            return db.Shifts.Where(s => s.ClosedOn == null && (everybodys || s.UserId == userId))
                .Select(s => new OpenDrawer { Id = s.Id, UserName = s.User.FullName, IsMine = s.UserId == userId })
                .ToList()
                .OrderByDescending(d => d.IsMine).ThenBy(d => d.UserName).ToList();
        }

        /// <summary>Every matching shift, for the Excel / PDF exports.</summary>
        public TableReport BuildTable(ShiftFilter filter)
        {
            var parts = new List<string>();
            if (filter.From.HasValue) parts.Add(Resources.Labels.FilterDateFrom + ": " + filter.From.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (filter.To.HasValue) parts.Add(Resources.Labels.FilterDateTo + ": " + filter.To.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (filter.UserId.HasValue) parts.Add(LanguageHelper.T("Cashier", "الكاشير") + ": " + db.Users.Where(u => u.Id == filter.UserId).Select(u => u.FullName).FirstOrDefault());
            if (!string.IsNullOrEmpty(filter.State)) parts.Add(Resources.Labels.FilterStatus + ": " + ShiftText.State(filter.State));

            return new TableReport
            {
                Title = LanguageHelper.T("Cashier shifts", "ورديات الكاشير"),
                Subtitle = string.Join(" | ", parts),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Shift", "الوردية")),
                    new ExcelColumn(LanguageHelper.T("Cashier", "الكاشير")),
                    new ExcelColumn(LanguageHelper.T("Opened", "فُتحت"), ExcelExportHelper.DateTimeFormat),
                    new ExcelColumn(LanguageHelper.T("Closed", "أُغلقت"), ExcelExportHelper.DateTimeFormat),
                    new ExcelColumn(LanguageHelper.T("Opening cash", "نقدية البداية"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Cash sales", "مبيعات نقدية"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Card sales", "مبيعات بالبطاقة"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Expected", "المتوقع"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Counted", "المعدود"), ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(LanguageHelper.T("Difference", "الفرق"), ExcelExportHelper.MoneyFormat)
                },
                Rows = Rows(Filter(filter).OrderByDescending(s => s.CreatedOn).ThenBy(s => s.Id)).Select(r => new object[]
                {
                    r.Number, r.UserName, r.OpenedAt, r.ClosedAt, r.OpeningCash, r.CashSales, r.CardSales, r.Expected, r.Counted, r.Difference
                }).ToList()
            };
        }

        private IQueryable<Shift> Filter(ShiftFilter filter)
        {
            var query = db.Shifts.AsQueryable();
            if (filter.From.HasValue)
            {
                var from = AppTime.ToUtc(filter.From.Value.Date);
                query = query.Where(s => s.CreatedOn >= from);
            }
            if (filter.To.HasValue)
            {
                var end = AppTime.ToUtc(filter.To.Value.Date.AddDays(1));
                query = query.Where(s => s.CreatedOn < end);
            }
            if (filter.UserId.HasValue)
                query = query.Where(s => s.UserId == filter.UserId);

            switch (filter.State)
            {
                case ShiftFilter.Open: return query.Where(s => s.ClosedOn == null);
                case ShiftFilter.Closed: return query.Where(s => s.ClosedOn != null);
                case ShiftFilter.Short: return query.Where(s => s.CountedCash < s.ExpectedCash);
                case ShiftFilter.Over: return query.Where(s => s.CountedCash > s.ExpectedCash);
                default: return query;
            }
        }

        private List<ShiftRow> Rows(IQueryable<Shift> shifts)
        {
            var rows = shifts.Select(s => new
            {
                s.Id, s.ShiftNumber, s.UserId, s.User.FullName, s.CreatedOn, s.ClosedOn, s.OpeningCash, s.ExpectedCash, s.CountedCash,
                Cash = db.Invoices.Where(i => i.ShiftId == s.Id && i.PaymentMethod == PaymentMethod.Cash).Sum(i => i.TotalAmount),
                Card = db.Invoices.Where(i => i.ShiftId == s.Id && i.PaymentMethod == PaymentMethod.Card).Sum(i => i.TotalAmount),
                Moved = db.CashMovements.Where(m => m.ShiftId == s.Id).Sum(m => m.Type == CashMovement.In ? m.Amount : -m.Amount)
            }).ToList();

            return rows.Select(s => new ShiftRow
            {
                Id = s.Id, Number = s.ShiftNumber, UserId = s.UserId, UserName = s.FullName,
                OpenedAt = AppTime.ToLocal(s.CreatedOn), ClosedAt = s.ClosedOn.HasValue ? AppTime.ToLocal(s.ClosedOn.Value) : (DateTime?)null,
                OpeningCash = s.OpeningCash, CashSales = s.Cash, CardSales = s.Card,
                Expected = s.ExpectedCash ?? s.OpeningCash + s.Cash + s.Moved, Counted = s.CountedCash,
                IsLeftOpen = !s.ClosedOn.HasValue && IsLeftOpen(s.CreatedOn)
            }).ToList();
        }

        // ---------- helpers ----------

        private static bool IsLeftOpen(DateTime openedOn)
        {
            return AppTime.UtcNow - openedOn > TimeSpan.FromHours(LeftOpenHours);
        }

        private static bool IsCash(decimal? amount)
        {
            return amount >= 0 && amount <= MaxCash;
        }

        private static decimal Money(decimal amount)
        {
            return Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        }

        private static string Trimmed(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
    }
}
