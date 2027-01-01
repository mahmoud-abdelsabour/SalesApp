using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Dukkan.Data;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Services.Common;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;

namespace Dukkan.Services
{
    public class InvoiceService
    {
        private const int PageSize = 20;
        private const decimal MaxAmountPaid = 9999999;   // more than this is a slip (or a scanned barcode)
        private const string SystemName = "System";

        private readonly AppDbContext db;

        public InvoiceService(AppDbContext db)
        {
            this.db = db;
        }

        // ---------- listing ----------

        public PagedResult<InvoiceListViewModel> GetPage(int page, string dateFrom, string dateTo, Guid? customerId, string status, string payment = null)
        {
            using (db.IncludeDeleted())
            {
                var query = Filter(dateFrom, dateTo, customerId, status, payment)
                    .Select(i => new InvoiceListViewModel
                    {
                        Id = i.Id,
                        InvoiceNumber = i.InvoiceNumber,
                        CustomerName = i.Customer.FullName,
                        InvoiceDate = i.InvoiceDate,
                        TotalAmount = i.TotalAmount,
                        PaymentMethod = i.PaymentMethod,
                        Status = i.Status
                    })
                    .OrderByDescending(i => i.InvoiceDate);

                return PagedResult<InvoiceListViewModel>.Create(query, page, PageSize);
            }
        }

        /// <summary>Every matching invoice, for the Excel / PDF exports (no paging).</summary>
        public TableReport BuildTable(string dateFrom, string dateTo, Guid? customerId, string status, string payment = null)
        {
            using (db.IncludeDeleted())
            {
                var rows = Filter(dateFrom, dateTo, customerId, status, payment)
                    .OrderByDescending(i => i.InvoiceDate)
                    .Select(i => new
                    {
                        i.InvoiceNumber,
                        Customer = i.Customer.FullName,
                        i.InvoiceDate,
                        i.SubTotal,
                        i.InvoiceDiscountPct,
                        i.InvoiceDiscountAmt,
                        i.TotalAmount,
                        i.PaymentMethod,
                        i.Status,
                        CreatedBy = db.Users.Where(u => u.Id == i.CreatedBy).Select(u => u.FullName).FirstOrDefault()
                    })
                    .ToList();

                var parts = new List<string>();
                if (!string.IsNullOrEmpty(dateFrom)) parts.Add(Resources.Labels.FilterDateFrom + ": " + dateFrom);
                if (!string.IsNullOrEmpty(dateTo)) parts.Add(Resources.Labels.FilterDateTo + ": " + dateTo);
                if (!string.IsNullOrEmpty(status)) parts.Add(Resources.Labels.InvoiceStatus + ": " + InvoiceStatusText.For(status));
                if (!string.IsNullOrEmpty(payment)) parts.Add(LanguageHelper.T("Payment", "الدفع") + ": " + ShiftText.Payment(payment));

                return new TableReport
                {
                    Title = Resources.Labels.Invoices,
                    Subtitle = string.Join(" | ", parts),
                    Columns = new List<ExcelColumn>
                    {
                        new ExcelColumn(Resources.Labels.InvoiceNumber),
                        new ExcelColumn(Resources.Labels.InvoiceCustomer),
                        new ExcelColumn(Resources.Labels.InvoiceDate, ExcelExportHelper.DateTimeFormat),
                        new ExcelColumn(Resources.Labels.InvoiceSubTotal, ExcelExportHelper.MoneyFormat),
                        new ExcelColumn(Resources.Labels.InvoiceDiscount, ExcelExportHelper.MoneyFormat),
                        new ExcelColumn(Resources.Labels.InvoiceDiscountAmt, ExcelExportHelper.MoneyFormat),
                        new ExcelColumn(Resources.Labels.InvoiceTotal, ExcelExportHelper.MoneyFormat),
                        new ExcelColumn(LanguageHelper.T("Payment", "الدفع")),
                        new ExcelColumn(Resources.Labels.InvoiceStatus),
                        new ExcelColumn(LanguageHelper.T("Created by", "أنشأها"))
                    },
                    Rows = rows.Select(r => new object[]
                    {
                        r.InvoiceNumber, r.Customer, r.InvoiceDate, r.SubTotal, r.InvoiceDiscountPct,
                        r.InvoiceDiscountAmt, r.TotalAmount, ShiftText.Payment(r.PaymentMethod), InvoiceStatusText.For(r.Status), r.CreatedBy ?? SystemName
                    }).ToList()
                };
            }
        }

        /// <summary>One invoice with its customer and items (details, print and Excel), or null.</summary>
        public InvoiceDetailsViewModel GetDetails(Guid id)
        {
            using (db.IncludeDeleted())
            {
                var details = db.Invoices
                    .Where(i => i.Id == id && !i.IsDeleted)
                    .Select(i => new InvoiceDetailsViewModel
                    {
                        Id = i.Id,
                        InvoiceNumber = i.InvoiceNumber,
                        CustomerName = i.Customer.FullName,
                        CustomerPhone = i.Customer.Phone,
                        CustomerEmail = i.Customer.Email,
                        InvoiceDate = i.InvoiceDate,
                        SubTotal = i.SubTotal,
                        InvoiceDiscountPct = i.InvoiceDiscountPct,
                        InvoiceDiscountAmt = i.InvoiceDiscountAmt,
                        TotalAmount = i.TotalAmount,
                        AmountPaid = i.AmountPaid,
                        PaymentMethod = i.PaymentMethod,
                        ShiftId = i.ShiftId,
                        ShiftNumber = i.Shift.ShiftNumber,
                        Notes = i.Notes,
                        Status = i.Status,
                        CreatedBy = db.Users.Where(u => u.Id == i.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
                        Items = i.Items.Where(x => !x.IsDeleted).Select(item => new InvoiceItemViewModel
                        {
                            ProductId = item.ProductId,
                            ProductName = item.ProductName,
                            UnitPrice = item.UnitPrice,
                            Quantity = item.Quantity,
                            DiscountPct = item.DiscountPct,
                            DiscountAmt = item.DiscountAmt,
                            LineTotal = item.LineTotal
                        }).ToList()
                    })
                    .FirstOrDefault();

                if (details != null && details.CreatedBy == null)
                    details.CreatedBy = SystemName;

                return details;
            }
        }

        // ---------- creating ----------

        /// <summary>Checks the submitted form (customer, items, quantities, discounts).</summary>
        public ServiceResult Validate(InvoiceCreateViewModel model)
        {
            if (!model.CustomerId.HasValue)
                return ServiceResult.Fail(LanguageHelper.T("Please select a customer.", "اختر عميلاً."));

            if (model.Items.Count == 0)
                return ServiceResult.Fail(Resources.Labels.InvoiceNoItems);

            foreach (var item in model.Items)
            {
                if (item.Quantity <= 0)
                    return ServiceResult.Fail(Resources.Labels.InvoiceInvalidQty);

                if (item.DiscountPct < 0 || item.DiscountPct > 100)
                    return ServiceResult.Fail(Resources.Labels.InvoiceInvalidDiscount);
            }

            if (model.InvoiceDiscountPct < 0 || model.InvoiceDiscountPct > 100)
                return ServiceResult.Fail(Resources.Labels.InvoiceInvalidDiscount);

            if (model.AmountPaid < 0 || model.AmountPaid > MaxAmountPaid)
                return ServiceResult.Fail(LanguageHelper.T("The amount paid is not valid.", "المبلغ المدفوع غير صحيح."));

            if (!PaymentMethod.IsKnown(model.PaymentMethod))
                return ServiceResult.Fail(LanguageHelper.T("Choose how the customer paid: cash or card.", "اختر طريقة الدفع: نقدي أو بطاقة."));

            return ServiceResult.Ok();
        }

        /// <summary>
        /// Saves a confirmed invoice and deducts stock, all in one transaction.
        /// Returns the new invoice id.
        /// </summary>
        public ServiceResult<Guid> Create(InvoiceCreateViewModel model)
        {
            var customerId = model.CustomerId.GetValueOrDefault();
            if (!db.Customers.Any(c => c.Id == customerId))
                return ServiceResult<Guid>.Fail(LanguageHelper.T("Customer not found.", "العميل غير موجود."));

            using (var transaction = db.Database.BeginTransaction())
            {
                try
                {
                    var shift = new ShiftService(db).TakeForSale();
                    if (!shift.Success)
                        return ServiceResult<Guid>.Fail(shift.Error);

                    var invoice = new Invoice
                    {
                        InvoiceNumber = GenerateNumber(),
                        CustomerId = customerId,
                        InvoiceDate = AppTime.Now,
                        InvoiceDiscountPct = model.InvoiceDiscountPct,
                        Notes = model.Notes,
                        PaymentMethod = model.PaymentMethod,
                        ShiftId = shift.Value,
                        Status = InvoiceStatus.Confirmed
                    };

                    decimal subTotal = 0;
                    var invoiceItems = new List<InvoiceItem>();

                    // Total requested per product (the same product may appear on several lines)
                    var requestedByProduct = model.Items
                        .GroupBy(i => i.ProductId)
                        .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

                    foreach (var item in model.Items)
                    {
                        var product = db.Products.FirstOrDefault(p => p.Id == item.ProductId);
                        if (product == null)
                            return ServiceResult<Guid>.Fail(LanguageHelper.T("Product not found.", "المنتج غير موجود."));

                        if (item.Quantity <= 0)
                            return ServiceResult<Guid>.Fail(Resources.Labels.InvoiceInvalidQty);

                        if (requestedByProduct[item.ProductId] > product.StockQuantity)
                            return ServiceResult<Guid>.Fail(LanguageHelper.T(product.NameEn, product.NameAr) + ": " + Resources.Labels.InvoiceExceedsStock +
                                LanguageHelper.T(" (Available: ", " (المتاح: ") + product.StockQuantity + ")");

                        decimal discountAmt = Money(product.Price * item.Quantity * item.DiscountPct / 100);
                        decimal lineTotal = (product.Price * item.Quantity) - discountAmt;

                        invoiceItems.Add(new InvoiceItem
                        {
                            ProductId = product.Id,
                            ProductName = product.NameEn,
                            UnitPrice = product.Price,
                            UnitCost = product.CostPrice,
                            Quantity = item.Quantity,
                            DiscountPct = item.DiscountPct,
                            DiscountAmt = discountAmt,
                            LineTotal = lineTotal
                        });

                        subTotal += lineTotal;
                    }

                    // Invoice level discount
                    decimal invoiceDiscountAmt = Money(subTotal * model.InvoiceDiscountPct / 100);

                    invoice.SubTotal = subTotal;
                    invoice.InvoiceDiscountAmt = invoiceDiscountAmt;
                    invoice.TotalAmount = subTotal - invoiceDiscountAmt;

                    if (model.PaidExact || model.AmountPaid.HasValue && model.PaymentMethod == PaymentMethod.Card)
                        invoice.AmountPaid = invoice.TotalAmount;
                    else if (model.AmountPaid.HasValue)
                        invoice.AmountPaid = Money(model.AmountPaid.Value);

                    // the total is given because a price may have changed since the cashier's screen loaded
                    if (invoice.AmountPaid < invoice.TotalAmount)
                        return ServiceResult<Guid>.Fail(LanguageHelper.T("The amount paid is less than the total: ", "المبلغ المدفوع أقل من الإجمالي: ") +
                            invoice.TotalAmount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture));

                    db.Invoices.Add(invoice);
                    SaveWithNumberRetry(invoice);

                    foreach (var item in invoiceItems)
                        item.InvoiceId = invoice.Id;

                    db.InvoiceItems.AddRange(invoiceItems);
                    db.SaveChanges();

                    // Deduct stock (the Product row version rejects two invoices selling the same stock at once)
                    foreach (var item in invoiceItems)
                    {
                        var product = db.Products.Find(item.ProductId);
                        if (product != null)
                        {
                            product.StockQuantity -= item.Quantity;
                            if (product.StockQuantity < 0) product.StockQuantity = 0;
                        }
                    }
                    db.SaveChanges();

                    transaction.Commit();
                    return ServiceResult<Guid>.Ok(invoice.Id);
                }
                catch (DbUpdateConcurrencyException)
                {
                    // Another invoice changed the same product's stock at the same time
                    transaction.Rollback();
                    return ServiceResult<Guid>.Fail(LanguageHelper.T("Stock was changed by another transaction. Please review quantities and try again.", "تغيّر المخزون بعملية أخرى. راجع الكميات وحاول مرة أخرى."));
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    return ServiceResult<Guid>.Fail(LanguageHelper.T("Error saving invoice: ", "تعذّر حفظ الفاتورة: ") + ex.Message);
                }
            }
        }

        // ---------- cancelling ----------

        /// <summary>
        /// Marks the invoice cancelled and returns each item's quantity to stock, in one transaction. The money of
        /// a cash sale leaves the drawer of <paramref name="drawer"/> (an open shift); null when it didn't come from a drawer.
        /// </summary>
        public ServiceResult Cancel(Guid id, Guid? drawer = null)
        {
            var invoice = db.Invoices.FirstOrDefault(i => i.Id == id);
            if (invoice == null)
                return ServiceResult.Fail(LanguageHelper.T("Invoice not found.", "الفاتورة غير موجودة."));

            if (invoice.Status == InvoiceStatus.Cancelled)
                return ServiceResult.Fail(LanguageHelper.T("Invoice is already cancelled.", "الفاتورة ملغاة بالفعل."));

            using (var transaction = db.Database.BeginTransaction())
            {
                try
                {
                    // two people cancelling it at the same moment would return the stock and the money twice
                    if (!db.Invoices.FromSqlInterpolated($"SELECT * FROM Invoices WITH (UPDLOCK) WHERE Id = {id}").Any(i => i.Status != InvoiceStatus.Cancelled))
                        return ServiceResult.Fail(LanguageHelper.T("Invoice is already cancelled.", "الفاتورة ملغاة بالفعل."));

                    bool refund = drawer.HasValue && invoice.PaymentMethod != PaymentMethod.Card && invoice.TotalAmount > 0;
                    if (refund && !new ShiftService(db).HoldOpen(drawer.Value))
                        return ServiceResult.Fail(LanguageHelper.T("That shift is closed. Choose another drawer.", "تلك الوردية مغلقة. اختر درجاً آخر."));

                    var items = db.InvoiceItems.Where(i => i.InvoiceId == id).ToList();
                    // the stock goes back even to a product that has been deleted since
                    using (db.IncludeDeleted())
                    {
                        foreach (var item in items)
                        {
                            var product = db.Products.FirstOrDefault(p => p.Id == item.ProductId);
                            if (product != null)
                                product.StockQuantity += item.Quantity;
                        }
                    }

                    if (refund)
                        db.CashMovements.Add(new CashMovement { ShiftId = drawer.Value, Type = CashMovement.Refund, Amount = invoice.TotalAmount, InvoiceId = id });

                    invoice.Status = InvoiceStatus.Cancelled;
                    db.SaveChanges();
                    transaction.Commit();

                    return ServiceResult.Ok(LanguageHelper.T("Invoice cancelled successfully.", "تم إلغاء الفاتورة."));
                }
                catch (DbUpdateConcurrencyException)
                {
                    transaction.Rollback();
                    return ServiceResult.Fail(LanguageHelper.T("Stock was changed by another transaction. Please try again.", "تغيّر المخزون بعملية أخرى. حاول مرة أخرى."));
                }
                catch (Exception)
                {
                    transaction.Rollback();
                    return ServiceResult.Fail(LanguageHelper.T("Error cancelling invoice.", "تعذّر إلغاء الفاتورة."));
                }
            }
        }

        // ---------- helpers ----------

        // Each discount is rounded to 2 decimals on its own, so the printed amounts always add up to the
        // total (left alone, the database cuts the extra decimals off instead of rounding them)
        private static decimal Money(decimal amount)
        {
            return Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        }

        // Date / customer / status filters, shared by the list and the exports
        private IQueryable<Invoice> Filter(string dateFrom, string dateTo, Guid? customerId, string status, string payment)
        {
            var query = db.Invoices.Where(i => !i.IsDeleted);

            if (!string.IsNullOrEmpty(payment))
                query = query.Where(i => i.PaymentMethod == payment);

            if (!string.IsNullOrEmpty(dateFrom))
            {
                DateTime from;
                if (DateTime.TryParse(dateFrom, out from))
                    query = query.Where(i => i.InvoiceDate >= from);
            }

            if (!string.IsNullOrEmpty(dateTo))
            {
                DateTime to;
                if (DateTime.TryParse(dateTo, out to))
                {
                    DateTime toEndOfDay = to.Date.AddDays(1);
                    query = query.Where(i => i.InvoiceDate < toEndOfDay);
                }
            }

            if (customerId.HasValue)
                query = query.Where(i => i.CustomerId == customerId.Value);

            if (!string.IsNullOrEmpty(status))
                query = query.Where(i => i.Status == status);

            return query;
        }

        // Next number for today: INV-yyyyMMdd-0001, 0002, ...
        private string GenerateNumber()
        {
            string prefix = "INV-" + AppTime.Now.ToString("yyyyMMdd") + "-";

            // a number is never reused, not even a deleted invoice's
            Invoice lastInvoice;
            using (db.IncludeDeleted())
            {
                lastInvoice = db.Invoices
                    .Where(i => i.InvoiceNumber.StartsWith(prefix))
                    .OrderByDescending(i => i.InvoiceNumber)
                    .FirstOrDefault();
            }

            int nextNumber = 1;
            if (lastInvoice != null)
            {
                string lastPart = lastInvoice.InvoiceNumber.Replace(prefix, "");
                int lastNumber;
                if (int.TryParse(lastPart, out lastNumber))
                    nextNumber = lastNumber + 1;
            }

            return prefix + nextNumber.ToString("D4");
        }

        // The unique index on InvoiceNumber guards against simultaneous saves;
        // on a collision, generate a fresh number and retry.
        private void SaveWithNumberRetry(Invoice invoice)
        {
            const int maxAttempts = 5;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    db.SaveChanges();
                    return;
                }
                catch (DbUpdateException ex) when (attempt < maxAttempts && DatabaseErrors.IsDuplicateKey(ex))
                {
                    invoice.InvoiceNumber = GenerateNumber();
                }
            }
        }
    }
}
