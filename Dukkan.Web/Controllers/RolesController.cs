using System;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Models;
using Dukkan.Services.Security;
using Dukkan.Web.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Controllers
{
    [Permission(Permissions.RolesManage)]
    public class RolesController : AppController
    {
        private RoleService Roles
        {
            get { return new RoleService(Db, UserAccess.Current); }
        }

        // GET: Roles
        public ActionResult Index(int page = 1)
        {
            var paged = Roles.GetPage(page);
            SetPaging(paged, new { });
            return View(paged.Items);
        }

        // GET: Roles/Create
        public ActionResult Create()
        {
            return View("Form", new RoleViewModel());
        }

        // POST: Roles/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create(RoleViewModel model)
        {
            if (!ModelState.IsValid)
                return View("Form", model);

            var result = Roles.Create(model);
            if (!result.Success)
            {
                AddModelError(result);
                return View("Form", model);
            }

            return RedirectWithSuccess();
        }

        // GET: Roles/Edit/5
        public ActionResult Edit(Guid id)
        {
            var model = Roles.GetForEdit(id);
            if (model == null)
                return NotFound();

            return View("Form", model);
        }

        // POST: Roles/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit(Guid id, RoleViewModel model)
        {
            model.Id = id;
            if (!ModelState.IsValid)
                return View("Form", model);

            var result = Roles.Update(id, model);
            if (result.IsNotFound)
                return NotFound();
            if (!result.Success)
            {
                AddModelError(result);
                return View("Form", model);
            }

            return RedirectWithSuccess();
        }

        // POST: Roles/Delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Delete(Guid id)
        {
            return JsonOutcome(Roles.Delete(id));
        }
    }
}
