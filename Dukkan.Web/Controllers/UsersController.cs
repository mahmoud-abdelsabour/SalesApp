using System;
using System.Linq;
using System.Web.Mvc;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Models;
using Dukkan.Services.Resources;
using Dukkan.Services.Security;
using Dukkan.Web.Filters;
using Dukkan.Web.Helpers;
using Dukkan.Web.Security;

namespace Dukkan.Web.Controllers
{
    [Permission(Permissions.UsersManage)]
    public class UsersController : AppController
    {
        private UserService service;

        // created on first use: the signed-in user is only known once the request is running
        private UserService users
        {
            get { return service ?? (service = new UserService(Db, new SessionService(Db), UserAccess.Current)); }
        }

        // GET: Users
        public ActionResult Index()
        {
            return View(users.GetAll(User.Identity.Name));
        }

        // GET: Users/Create
        public ActionResult Create()
        {
            return UserForm(new UserViewModel());
        }

        // POST: Users/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create(UserViewModel model)
        {
            if (string.IsNullOrEmpty(model.Password))
                ModelState.AddModelError("Password", Labels.RequiredPassword);

            if (!ModelState.IsValid)
                return UserForm(model);

            var result = users.Create(model);
            if (!result.Success)
            {
                AddModelError(result);
                return UserForm(model);
            }

            return RedirectWithSuccess();
        }

        // GET: Users/Edit/5
        public ActionResult Edit(Guid id)
        {
            var model = users.Get(id, User.Identity.Name);
            if (model == null)
                return HttpNotFound();
            if (!model.CanManage)
                return AccessDenied.Result(HttpContext);

            return View(model);
        }

        // POST: Users/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit(Guid id, UserViewModel model)
        {
            // The password isn't edited here
            ModelState.Remove("Password");
            model.Id = id;

            if (!users.CanManage(id, User.Identity.Name))
                return AccessDenied.Result(HttpContext);

            if (!ModelState.IsValid)
                return UserForm(model);

            var result = users.Update(id, model, User.Identity.Name);
            if (result.IsNotFound)
                return HttpNotFound();
            if (!result.Success)
            {
                AddModelError(result);
                return UserForm(model);
            }

            // The login cookie stores the username: reissue it so the current session keeps working
            if (result.Value)
            {
                var cookie = AuthCookieHelper.CreateRenamedCookie(Request, model.Username);
                if (cookie != null)
                    Response.Cookies.Add(cookie);
            }

            return RedirectWithSuccess();
        }

        // The create / edit form with its role drop-down
        private ActionResult UserForm(UserViewModel model)
        {
            users.FillRoleOptions(model);
            return View(model);
        }

        // GET: Users/MyPassword  (the user menu's "Change password", open to every signed-in user)
        [Permission(PermissionAttribute.AnySignedInUser)]
        public ActionResult MyPassword()
        {
            var id = Db.Users.Where(u => u.Username == User.Identity.Name).Select(u => u.Id).First();
            return RedirectToAction("ResetPassword", new { id });
        }

        // GET: Users/ResetPassword/5  (own password only; the service enforces it)
        [Permission(PermissionAttribute.AnySignedInUser)]
        public ActionResult ResetPassword(Guid id)
        {
            var form = users.GetResetPasswordForm(id, User.Identity.Name);
            if (form.IsNotFound)
                return HttpNotFound();
            if (!form.Success)
            {
                TempData["Error"] = form.Error;
                return AfterPassword();
            }

            return View(form.Value);
        }

        // POST: Users/ResetPassword/5
        [Permission(PermissionAttribute.AnySignedInUser)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ResetPassword(Guid id, ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var result = users.ResetPassword(id, model, User.Identity.Name);
            if (result.IsNotFound)
                return HttpNotFound();
            if (!result.Success)
            {
                TempData["Error"] = result.Error;
                return AfterPassword();
            }

            TempData["Success"] = Labels.SaveSuccess;
            return AfterPassword();
        }

        // Back to the users list for those who manage users, otherwise to their own start page
        private ActionResult AfterPassword()
        {
            if (UserAccess.Current.Has(Permissions.UsersManage))
                return RedirectToAction("Index");

            return Redirect(UserAccess.Current.LandingUrl ?? "~/");
        }

        // POST: Users/ToggleActive/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult ToggleActive(Guid id)
        {
            var result = users.ToggleActive(id, User.Identity.Name, AuthCookieHelper.GetSessionToken(Request));
            if (!result.Success)
                return Json(new { success = false, message = result.Error });

            return Json(new
            {
                success = true,
                message = result.Message,
                isActive = result.Value.IsActive,
                signOut = result.Value.SignOut
            });
        }
    }
}
