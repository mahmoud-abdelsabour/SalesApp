using System;
using System.Collections.Generic;
using System.Linq;
using Dukkan.Data.Auditing;
using Dukkan.Data.Entities;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;
using Dukkan.Services.Resources;
using Dukkan.Services.Security;
using Dukkan.Web.Filters;
using Dukkan.Web.Helpers;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Controllers
{
    [Permission(Permissions.InvoicesView)]
    public class InvoicesController : AppController
    {
        private readonly InvoiceService invoices;
        private readonly CategoryService categories;
        private readonly ProductService products;

        public InvoicesController()
        {
            invoices = new InvoiceService(Db);
            categories = new CategoryService(Db);
            products = new ProductService(Db, categories);
        }

        // GET: Invoices
        public ActionResult Index(int page = 1, string dateFrom = null, string dateTo = null, Guid? customerId = null, string status = null, string payment = null)
        {
            var paged = invoices.GetPage(page, dateFrom, dateTo, customerId, status, payment);
            SetPaging(paged, new { dateFrom, dateTo, customerId, status, payment });

            // Keep filter values for the form
            ViewBag.DateFrom = dateFrom;
            ViewBag.DateTo = dateTo;
            ViewBag.CustomerId = customerId;
            ViewBag.Status = status;
            ViewBag.Payment = payment;

            return View(paged.Items);
        }

        // GET: Invoices/Export  (Excel list, all rows)
        public ActionResult Export(string dateFrom = null, string dateTo = null, Guid? customerId = null, string status = null, string payment = null)
        {
            return ExcelFile(invoices.BuildTable(dateFrom, dateTo, customerId, status, payment), "Invoices");
        }

        // GET: Invoices/ExportPdf  (printable list; use the browser's "Save as PDF")
        public ActionResult ExportPdf(string dateFrom = null, string dateTo = null, Guid? customerId = null, string status = null, string payment = null)
        {
            return PrintableReport(invoices.BuildTable(dateFrom, dateTo, customerId, status, payment));
        }

        // GET: Invoices/ExportDetails/5  (Excel for a single invoice)
        public ActionResult ExportDetails(Guid id)
        {
            var invoice = invoices.GetDetails(id);
            if (invoice == null)
                return NotFound();

            var bytes = ExcelExportHelper.BuildInvoice(invoice);
            Audit.Log(AuditActions.ExportExcel, invoice.InvoiceNumber, "Invoice", invoice.Id);
            return File(bytes, ExcelExportHelper.ContentType, ExcelExportHelper.FileName("Invoice_" + invoice.InvoiceNumber));
        }

        // GET: Invoices/Create
        [Permission(Permissions.InvoicesCreate)]
        public ActionResult Create()
        {
            ViewBag.Categories = categories.GetActive();
            ViewBag.MustOpenShift = new ShiftService(Db).GetState().MustOpen;
            return View(new InvoiceCreateViewModel());
        }

        // POST: Invoices/Create
        [Permission(Permissions.InvoicesCreate)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create(InvoiceCreateViewModel model)
        {
            if (model == null)
                model = new InvoiceCreateViewModel();

            if (model.Items == null)
                model.Items = new List<InvoiceItemViewModel>();

            // Needed whenever the form is shown again
            ViewBag.Categories = categories.GetActive();

            // this form asks how it was paid but not how much was handed over
            model.AmountPaid = null;
            model.PaidExact = false;

            var validation = invoices.Validate(model);
            if (!validation.Success)
            {
                AddModelError(validation);
                return View(model);
            }

            if (!ModelState.IsValid)
                return View(model);

            var result = invoices.Create(model);
            if (!result.Success)
            {
                AddModelError(result);
                return View(model);
            }

            TempData["Success"] = Labels.InvoiceSaved;
            // Details page prints the invoice automatically (print=true)
            return RedirectToAction("Details", new { id = result.Value, print = true });
        }

        // GET: Invoices/Details/5
        [Permission(Permissions.InvoicesView, Permissions.InvoicesCreate, Permissions.Pos)]
        public ActionResult Details(Guid id)
        {
            var invoice = invoices.GetDetails(id);
            if (invoice == null)
                return NotFound();

            return View(invoice);
        }

        // GET: Invoices/Print/5  (standalone printable page; use the browser's "Save as PDF")
        [Permission(Permissions.InvoicesView, Permissions.InvoicesCreate, Permissions.Pos)]
        public ActionResult Print(Guid id)
        {
            var invoice = invoices.GetDetails(id);
            if (invoice == null)
                return NotFound();

            Audit.Log(AuditActions.Print, invoice.InvoiceNumber, "Invoice", invoice.Id);

            return View(invoice);
        }

        // GET: Invoices/GetProducts?categoryId=1
        [Permission(Permissions.InvoicesCreate)]
        public JsonResult GetProducts(Guid? categoryId)
        {
            var items = products.GetActiveOptions(categoryId)
                .Select(p => new { id = p.Id, text = p.Text, price = p.Price, stock = p.Stock });

            return Json(items);
        }

        // GET: Invoices/CancelInfo/5  (what the cancel dialog says about the money)
        [Permission(Permissions.InvoicesCancel)]
        public JsonResult CancelInfo(Guid id)
        {
            var invoice = invoices.GetDetails(id);
            if (invoice == null)
                return Json(new { success = false, message = LanguageHelper.T("Invoice not found.", "الفاتورة غير موجودة.") });

            bool byCard = invoice.PaymentMethod == PaymentMethod.Card, money = invoice.TotalAmount > 0;
            bool choose = UserAccess.Current.Has(Permissions.ShiftsManage);
            var shifts = new ShiftService(Db);

            var drawer = shifts.DrawerForRefund(id, null, choose);
            if (!drawer.Success)
                return Json(new { success = false, message = drawer.Error });

            object drawers = null;
            if (choose && money && !byCard)
                drawers = shifts.GetOpenDrawers(true)
                    .Select(d => new { id = d.Id.ToString(), name = d.IsMine ? LanguageHelper.T("My drawer", "درجي") : LanguageHelper.T("Drawer of ", "درج ") + d.UserName })
                    .Append(new { id = "none", name = LanguageHelper.T("Not from a drawer", "ليس من درج") });

            return Json(new { success = true, amount = Ui.Amount(invoice.TotalAmount), byCard = byCard && money, fromMine = money && !byCard && drawer.Value.HasValue, drawers });
        }

        // POST: Invoices/Cancel/5  (drawer: the open shift that gives the money back; only those who manage shifts choose it)
        [Permission(Permissions.InvoicesCancel)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Cancel(Guid id, Guid? drawer = null)
        {
            if (!ModelState.IsValid)   // an unreadable drawer would mean "not from a drawer"
                return Json(new { success = false, message = LanguageHelper.T("Choose the drawer again.", "اختر الدرج مرة أخرى.") });

            var from = new ShiftService(Db).DrawerForRefund(id, drawer, UserAccess.Current.Has(Permissions.ShiftsManage));
            return JsonOutcome(from.Success ? invoices.Cancel(id, from.Value) : from);
        }
    }
}
