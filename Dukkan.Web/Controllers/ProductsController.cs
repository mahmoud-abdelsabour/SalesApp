using System;
using Dukkan.Data.Auditing;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Models;
using Dukkan.Web.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Controllers
{
    [Permission(Permissions.ProductsView)]
    public class ProductsController : AppController
    {
        private readonly ProductService products;

        public ProductsController()
        {
            products = new ProductService(Db, new CategoryService(Db));
        }

        // GET: Products
        public ActionResult Index(Guid? categoryId, int page = 1)
        {
            var paged = products.GetPage(categoryId, page);
            SetPaging(paged, new { categoryId });
            ViewBag.CategoryId = categoryId;
            ViewBag.Categories = products.GetCategoryList(categoryId);
            ViewBag.LowStock = new DashboardService(Db).GetLowStock(0);
            return View(paged.Items);
        }

        // GET: Products/Export  (Excel, all rows)
        public ActionResult Export(Guid? categoryId)
        {
            return ExcelFile(products.BuildTable(categoryId), "Products");
        }

        // GET: Products/ExportPdf  (printable list; use the browser's "Save as PDF")
        public ActionResult ExportPdf(Guid? categoryId)
        {
            return PrintableReport(products.BuildTable(categoryId));
        }

        // GET: Products/Labels  (barcode labels to print; ?id= starts with one product)
        public ActionResult Labels(Guid? id = null)
        {
            ViewBag.ProductId = id;
            ViewBag.Categories = products.GetCategoryList(null);
            return View();
        }

        // GET: Products/LabelProducts  (every product with the bars of its barcode)
        public JsonResult LabelProducts()
        {
            return Json(products.GetForLabels());
        }

        // POST: Products/LabelsPrinted  (for the activity log)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult LabelsPrinted(int labels, int products)
        {
            if (products < 1 || labels < products)
                return BadRequest();

            Audit.Log(AuditActions.Print, labels + "|" + products);
            return Ok();
        }

        // POST: Products/GiveStoreCodes  (to every product without a barcode)
        [Permission(Permissions.ProductsManage)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult GiveStoreCodes()
        {
            return JsonOutcome(products.GiveStoreCodes());
        }

        // GET: Products/Create
        [Permission(Permissions.ProductsManage)]
        public ActionResult Create()
        {
            return View(products.NewForm());
        }

        // POST: Products/Create
        [Permission(Permissions.ProductsManage)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create(ProductViewModel model)
        {
            if (!ModelState.IsValid)
            {
                products.FillCategories(model);
                return View(model);
            }

            var result = products.Create(model);
            if (!result.Success)
            {
                AddModelError(result);
                products.FillCategories(model);
                return View(model);
            }

            return RedirectWithSuccess();
        }

        // GET: Products/Edit/5
        [Permission(Permissions.ProductsManage)]
        public ActionResult Edit(Guid id)
        {
            var model = products.GetForEdit(id);
            if (model == null)
                return NotFound();

            return View(model);
        }

        // POST: Products/Edit/5
        [Permission(Permissions.ProductsManage)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit(Guid id, ProductViewModel model)
        {
            if (!ModelState.IsValid)
            {
                products.FillCategories(model);
                return View(model);
            }

            var result = products.Update(id, model);
            if (result.IsNotFound)
                return NotFound();
            if (!result.Success)
            {
                AddModelError(result);
                products.FillCategories(model);
                return View(model);
            }

            return RedirectWithSuccess();
        }

        // POST: Products/Delete/5
        [Permission(Permissions.ProductsManage)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Delete(Guid id)
        {
            return JsonOutcome(products.Delete(id));
        }
    }
}
