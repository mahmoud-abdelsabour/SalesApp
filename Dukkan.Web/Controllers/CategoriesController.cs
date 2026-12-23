using System;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Models;
using Dukkan.Web.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Controllers
{
    [Permission(Permissions.CategoriesView)]
    public class CategoriesController : AppController
    {
        private readonly CategoryService categories;

        public CategoriesController()
        {
            categories = new CategoryService(Db);
        }

        // GET: Categories
        public ActionResult Index(int page = 1)
        {
            var paged = categories.GetPage(page);
            SetPaging(paged, new { });
            return View(paged.Items);
        }

        // GET: Categories/Create
        [Permission(Permissions.CategoriesManage)]
        public ActionResult Create()
        {
            return View(new CategoryViewModel());
        }

        // POST: Categories/Create
        [Permission(Permissions.CategoriesManage)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create(CategoryViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var result = categories.Create(model);
            if (!result.Success)
            {
                AddModelError(result);
                return View(model);
            }

            return RedirectWithSuccess();
        }

        // GET: Categories/Edit/5
        [Permission(Permissions.CategoriesManage)]
        public ActionResult Edit(Guid id)
        {
            var model = categories.Get(id);
            if (model == null)
                return NotFound();

            return View(model);
        }

        // POST: Categories/Edit/5
        [Permission(Permissions.CategoriesManage)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit(Guid id, CategoryViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var result = categories.Update(id, model);
            if (result.IsNotFound)
                return NotFound();
            if (!result.Success)
            {
                AddModelError(result);
                return View(model);
            }

            return RedirectWithSuccess();
        }

        // POST: Categories/Delete/5
        [Permission(Permissions.CategoriesManage)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Delete(Guid id)
        {
            return JsonOutcome(categories.Delete(id));
        }
    }
}
