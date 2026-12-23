using WebApplication2.Filters;
using WebApplication2.Security;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using WebApplication2.Auditing;
using WebApplication2.Helpers;
using WebApplication2.Models.ViewModels;
using WebApplication2.Services;

namespace WebApplication2.Controllers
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
        public ActionResult Index(int page = 1, string dateFrom = null, string dateTo = null, Guid? customerId = null, string status = null)
        {
            var paged = invoices.GetPage(page, dateFrom, dateTo, customerId, status);
            SetPaging(paged, new { dateFrom, dateTo, customerId, status });

            // Keep filter values for the form
            ViewBag.DateFrom = dateFrom;
            ViewBag.DateTo = dateTo;
            ViewBag.CustomerId = customerId;
            ViewBag.Status = status;

            return View(paged.Items);
        }

        // GET: Invoices/Export  (Excel list, all rows)
        public ActionResult Export(string dateFrom = null, string dateTo = null, Guid? customerId = null, string status = null)
        {
            return ExcelFile(invoices.BuildTable(dateFrom, dateTo, customerId, status), "Invoices");
        }

        // GET: Invoices/ExportPdf  (printable list; use the browser's "Save as PDF")
        public ActionResult ExportPdf(string dateFrom = null, string dateTo = null, Guid? customerId = null, string status = null)
        {
            return PrintableReport(invoices.BuildTable(dateFrom, dateTo, customerId, status));
        }

        // GET: Invoices/ExportDetails/5  (Excel for a single invoice)
        public ActionResult ExportDetails(Guid id)
        {
            var invoice = invoices.GetDetails(id);
            if (invoice == null)
                return HttpNotFound();

            var bytes = ExcelExportHelper.BuildInvoice(invoice);
            Audit.Log(AuditActions.ExportExcel, invoice.InvoiceNumber, "Invoice", invoice.Id);
            return File(bytes, ExcelExportHelper.ContentType, ExcelExportHelper.FileName("Invoice_" + invoice.InvoiceNumber));
        }

        // GET: Invoices/Create
        [Permission(Permissions.InvoicesCreate)]
        public ActionResult Create()
        {
            ViewBag.Categories = categories.GetActive();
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

            // this form has no payment fields, so nothing is recorded about the payment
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

            TempData["Success"] = Resources.Labels.InvoiceSaved;
            // Details page prints the invoice automatically (print=true)
            return RedirectToAction("Details", new { id = result.Value, print = true });
        }

        // GET: Invoices/Details/5
        [Permission(Permissions.InvoicesView, Permissions.InvoicesCreate, Permissions.Pos)]
        public ActionResult Details(Guid id)
        {
            var invoice = invoices.GetDetails(id);
            if (invoice == null)
                return HttpNotFound();

            return View(invoice);
        }

        // GET: Invoices/Print/5  (standalone printable page; use the browser's "Save as PDF")
        [Permission(Permissions.InvoicesView, Permissions.InvoicesCreate, Permissions.Pos)]
        public ActionResult Print(Guid id)
        {
            var invoice = invoices.GetDetails(id);
            if (invoice == null)
                return HttpNotFound();

            Audit.Log(AuditActions.Print, invoice.InvoiceNumber, "Invoice", invoice.Id);

            return View(invoice);
        }

        // GET: Invoices/GetProducts?categoryId=1
        [Permission(Permissions.InvoicesCreate)]
        public JsonResult GetProducts(Guid? categoryId)
        {
            var items = products.GetActiveOptions(categoryId)
                .Select(p => new { id = p.Id, text = p.Text, price = p.Price, stock = p.Stock });

            return Json(items, JsonRequestBehavior.AllowGet);
        }

        // POST: Invoices/Cancel/5
        [Permission(Permissions.InvoicesCancel)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Cancel(Guid id)
        {
            return JsonOutcome(invoices.Cancel(id));
        }
    }
}
