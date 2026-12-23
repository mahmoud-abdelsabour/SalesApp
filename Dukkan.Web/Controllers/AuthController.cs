using System.Threading.Tasks;
using Dukkan.Data;
using Dukkan.Services;
using Dukkan.Services.Helpers;
using Dukkan.Services.Resources;
using Dukkan.Services.Security;
using Dukkan.Web.Helpers;
using Dukkan.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Controllers
{
    public class AuthController : Controller
    {
        private readonly AppDbContext db = new AppDbContext();
        private readonly SessionService sessions;

        public AuthController()
        {
            sessions = new SessionService(db);
        }

        public ActionResult Login()
        {
            if (User.Identity.IsAuthenticated)
                return Redirect(UserAccess.Current.LandingUrl ?? "~/Home/Index");

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var result = sessions.Login(model.Username, model.Password, model.TakeOver, Request.Headers.UserAgent);

            switch (result.Status)
            {
                case LoginStatus.InvalidCredentials:
                    ModelState.AddModelError("", Labels.InvalidCredentials);
                    return View(model);

                case LoginStatus.AlreadyLoggedIn:
                    // Ask the user to confirm ending the other session
                    ModelState.AddModelError("", Labels.AlreadyLoggedIn);
                    ViewBag.SessionConflict = true;
                    ModelState.Remove("TakeOver");
                    return View(model);
            }

            await AuthCookieHelper.SignIn(HttpContext, result.Username, result.SessionToken);
            return Redirect(UserAccess.ForUser(db, result.Username).LandingUrl ?? "~/Home/Index");
        }

        public async Task<ActionResult> Logout()
        {
            sessions.Logout(AuthCookieHelper.GetSessionToken(User));
            await AuthCookieHelper.SignOut(HttpContext);
            return RedirectToAction("Login");
        }

        [HttpPost]
        public JsonResult KeepAlive()
        {
            sessions.ValidateAndTouch(AuthCookieHelper.GetSessionToken(User));
            return Json(new { success = true });
        }

        public ActionResult SetLanguage(string lang)
        {
            if (lang == "ar" || lang == "en")
                LanguageHelper.SetLanguage(lang);

            string returnUrl = Request.Headers.Referer;
            return Redirect(string.IsNullOrEmpty(returnUrl) ? Url.Action("Index", "Home") : returnUrl);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }
    }
}
