using System;
using System.Web.Mvc;
using WebApplication2.Filters;
using WebApplication2.Models.ViewModels;
using WebApplication2.Security;
using WebApplication2.Services;

namespace WebApplication2.Controllers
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
                return HttpNotFound();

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
                return HttpNotFound();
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
