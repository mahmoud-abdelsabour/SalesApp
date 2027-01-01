using System;
using Dukkan.Data.Auditing;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Common;
using Dukkan.Services.Models;
using Dukkan.Services.Security;
using Dukkan.Web.Filters;
using Dukkan.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Controllers
{
    /// <summary>Everyone who sells has their own shift and drawer; those who manage shifts see all of them.</summary>
    [Permission(Permissions.Pos, Permissions.InvoicesCreate, Permissions.InvoicesCancel, Permissions.ShiftsManage)]
    public class ShiftsController : AppController
    {
        private readonly ShiftService shifts;

        public ShiftsController()
        {
            shifts = new ShiftService(Db);
        }

        private static bool IsManager
        {
            get { return UserAccess.Current.Has(Permissions.ShiftsManage); }
        }

        // ---------- one's own shift ----------

        // GET: Shifts/Mine
        public ActionResult Mine()
        {
            var open = shifts.GetState().Id;
            if (!open.HasValue)
                ViewBag.Last = shifts.GetMyLast();
            return View(open.HasValue ? shifts.GetDetails(open.Value) : null);
        }

        // POST: Shifts/Open  (from: the selling screen to go back to)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Open(decimal? openingCash, string from = null)
        {
            var result = shifts.Open(openingCash);
            if (!result.Success || from != "pos")   // the cashier screen shows the open shift itself, and has no room to spare
                Tell(result);

            switch (from)
            {
                case "pos": return Redirect("/Pos");
                case "invoice": return Redirect("/Invoices/Create");
                default: return RedirectToAction("Mine");
            }
        }

        // POST: Shifts/Move  (cash in or out of one's own drawer)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Move(string type, decimal? amount, string reason)
        {
            Tell(shifts.Move(type, amount, reason));
            return RedirectToAction("Mine");
        }

        // POST: Shifts/Close/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Close(Guid id, decimal? counted, string note = null)
        {
            var refused = RefuseOthers(id);
            if (refused != null)
                return refused;

            Tell(shifts.Close(id, counted, note));
            return RedirectToAction("Details", new { id });   // an open shift leads on to where it is closed
        }

        // ---------- every shift ----------

        // GET: Shifts
        [Permission(Permissions.ShiftsManage)]
        public ActionResult Index(ShiftFilter filter, int page = 1)
        {
            var paged = shifts.GetPage(page, filter);
            SetPaging(paged, RouteValues(filter));
            ViewBag.Filter = filter;
            ViewBag.People = shifts.GetPeople(filter);
            ViewBag.Cashiers = shifts.GetPeopleOptions();
            return View(paged.Items);
        }

        // GET: Shifts/Export
        [Permission(Permissions.ShiftsManage)]
        public ActionResult Export(ShiftFilter filter)
        {
            return ExcelFile(shifts.BuildTable(filter), "Shifts");
        }

        // GET: Shifts/ExportPdf
        [Permission(Permissions.ShiftsManage)]
        public ActionResult ExportPdf(ShiftFilter filter)
        {
            return PrintableReport(shifts.BuildTable(filter));
        }

        // GET: Shifts/Details/5
        public ActionResult Details(Guid id)
        {
            return Show(id, "Details");
        }

        // GET: Shifts/Print/5  (the closing report; use the browser's "Save as PDF")
        public ActionResult Print(Guid id)
        {
            return Show(id, "Print");
        }

        // POST: Shifts/Correct/5
        [Permission(Permissions.ShiftsManage)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Correct(Guid id, decimal? openingCash, decimal? counted, string note)
        {
            if (shifts.GetDetails(id) == null)
                return NotFound();

            Tell(shifts.Correct(id, openingCash, counted, note));
            return RedirectToAction("Details", new { id });
        }

        private ActionResult Show(Guid id, string view)
        {
            var refused = RefuseOthers(id);
            if (refused != null)
                return refused;

            var shift = shifts.GetDetails(id);
            // the drawer is counted before the expected amount is shown
            if (shift.IsOpen && !IsManager)
                return RedirectToAction("Mine");

            if (view == "Print")
                Audit.Log(AuditActions.Print, shift.Number, "Shift", shift.Id);
            return View(view, shift);
        }

        // somebody else's shift is only for those who manage shifts
        private ActionResult RefuseOthers(Guid id)
        {
            var owner = shifts.GetOwner(id);
            if (owner == null)
                return NotFound();
            return owner == Dukkan.Data.Security.CurrentUser.Id || IsManager ? null : (ActionResult)AccessDenied.Result(HttpContext);
        }

        private void Tell(ServiceResult result)
        {
            TempData[result.Success ? "Success" : "Error"] = result.Success ? result.Message : result.Error;
        }

        private static object RouteValues(ShiftFilter f)
        {
            return new { from = f.From?.ToString("yyyy-MM-dd"), to = f.To?.ToString("yyyy-MM-dd"), userId = f.UserId, state = f.State };
        }
    }
}
