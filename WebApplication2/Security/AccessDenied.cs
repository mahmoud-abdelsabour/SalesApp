using System.Web;
using System.Web.Mvc;
using WebApplication2.Auditing;
using WebApplication2.Helpers;

namespace WebApplication2.Security
{
    /// <summary>The 403 answer: a page for normal requests, JSON for background (AJAX) requests.</summary>
    public static class AccessDenied
    {
        public static ActionResult Result(HttpContextBase context)
        {
            Audit.Log(AuditActions.AccessDenied, context.Request.Path);

            context.Response.StatusCode = 403;
            context.Response.TrySkipIisCustomErrors = true;   // keep our own body

            if (context.Request.IsAjaxRequest())
            {
                return new JsonResult
                {
                    Data = new { success = false, message = Message },
                    JsonRequestBehavior = JsonRequestBehavior.AllowGet
                };
            }

            return new ViewResult { ViewName = "~/Views/Shared/AccessDenied.cshtml" };
        }

        public static string Message
        {
            get { return LanguageHelper.T("You don't have permission to do this.", "ليس لديك صلاحية لتنفيذ هذا الإجراء."); }
        }
    }
}
