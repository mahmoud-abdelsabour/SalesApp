using System;
using System.Linq;
using System.Web.Mvc;
using WebApplication2.Filters;
using WebApplication2.Security;
using WebApplication2.Services;

namespace WebApplication2.Controllers
{
    /// <summary>Deleted records and restoring them. Nothing can be deleted for good.</summary>
    [Permission(Permissions.RecycleBin)]
    public class RecycleBinController : AppController
    {
        private RecycleBinService service;

        // created on first use: the signed-in user is only known once the request is running
        private RecycleBinService bin
        {
            get { return service ?? (service = new RecycleBinService(Db, UserAccess.Current)); }
        }

        // GET: RecycleBin?type=Product&q=..&page=1
        public ActionResult Index(string type = null, string q = null, int page = 1)
        {
            type = RecycleBinService.Types.Contains(type) ? type : null;
            var paged = bin.GetPage(type, q, page);
            SetPaging(paged, new { type, q });
            ViewBag.Type = type;
            ViewBag.Search = q;
            return View(paged.Items);
        }

        // POST: RecycleBin/Restore/5?type=Product
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Restore(Guid id, string type)
        {
            return JsonOutcome(bin.Restore(type, id));
        }
    }
}
