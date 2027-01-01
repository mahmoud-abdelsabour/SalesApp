using System.Collections.Generic;
using System.Linq;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;
using Dukkan.Web.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Dukkan.Web.Controllers
{
    /// <summary>
    /// Fast cashier screen. It has no business rules of its own: sales are saved by the same
    /// InvoiceService as the regular Create Invoice page.
    /// </summary>
    [Permission(Permissions.Pos)]
    public class PosController : AppController
    {
        private readonly InvoiceService invoices;
        private readonly CategoryService categories;
        private readonly ProductService products;
        private readonly CustomerService customers;

        public PosController()
        {
            invoices = new InvoiceService(Db);
            categories = new CategoryService(Db);
            products = new ProductService(Db, categories);
            customers = new CustomerService(Db);
        }

        // GET: Pos
        public ActionResult Index()
        {
            return View(new ShiftService(Db).GetState());
        }

        // GET: Pos/Catalog  (everything the screen needs, loaded in one request)
        public JsonResult Catalog()
        {
            bool ar = LanguageHelper.IsArabic();

            return Json(new
            {
                categories = categories.GetActive().Select(c => new { id = c.Id, name = ar ? c.NameAr : c.NameEn }),
                products = products.GetPosCatalog(),
                lowStock = new SettingsService(Db).GetLowStockThreshold()
            });
        }

        // POST: Pos/Checkout  (no CustomerId = walk-in customer, no AmountPaid = paid the exact total)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Checkout(InvoiceCreateViewModel model)
        {
            if (model == null)
                model = new InvoiceCreateViewModel();

            if (model.Items == null)
                model.Items = new List<InvoiceItemViewModel>();

            if (!model.CustomerId.HasValue)
                model.CustomerId = customers.GetOrCreateWalkInId();

            // text that isn't a number arrives as "empty", which would mean "paid exactly"
            if (ModelState.GetFieldValidationState("AmountPaid") == ModelValidationState.Invalid)
                return Json(new { success = false, message = LanguageHelper.T("The amount paid is not valid.", "المبلغ المدفوع غير صحيح.") });

            model.PaidExact = !model.AmountPaid.HasValue;

            var validation = invoices.Validate(model);
            if (!validation.Success)
                return Json(new { success = false, message = validation.Error });

            var result = invoices.Create(model);
            if (!result.Success)
                return Json(new { success = false, message = result.Error });

            var invoice = invoices.GetDetails(result.Value);
            return Json(new { success = true, id = result.Value, number = invoice.InvoiceNumber, total = invoice.TotalAmount, paid = invoice.AmountPaid, change = invoice.Change });
        }
    }
}
