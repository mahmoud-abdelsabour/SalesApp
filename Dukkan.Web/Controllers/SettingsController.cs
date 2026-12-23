using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Models;
using Dukkan.Web.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Controllers
{
    /// <summary>The one place for application-wide options.</summary>
    [Permission(Permissions.SettingsManage)]
    public class SettingsController : AppController
    {
        private readonly SettingsService settings;

        public SettingsController()
        {
            settings = new SettingsService(Db);
        }

        // GET: Settings
        public ActionResult Index()
        {
            return View(settings.GetAll());
        }

        // POST: Settings
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Index(SettingsViewModel model)
        {
            // text that isn't a number arrives as "empty", which would mean "keep everything"
            if (!ModelState.IsValid)
                return View(model);

            var result = settings.Save(model);
            if (!result.Success)
            {
                AddModelError(result);
                return View(model);
            }

            TempData["Success"] = result.Message;
            return RedirectToAction("Index");
        }
    }
}
