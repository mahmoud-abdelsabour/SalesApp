using Dukkan.Data.Auditing;
using Dukkan.Services.Helpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Security
{
    /// <summary>The 403 answer: a page for normal requests, JSON for background (AJAX) requests.</summary>
    public static class AccessDenied
    {
        public static ActionResult Result(HttpContext context)
        {
            Audit.Log(AuditActions.AccessDenied, context.Request.Path);

            if (context.Request.Headers.XRequestedWith == "XMLHttpRequest")
                return new JsonResult(new { success = false, message = Message }) { StatusCode = StatusCodes.Status403Forbidden };

            return new ViewResult { ViewName = "~/Views/Shared/AccessDenied.cshtml", StatusCode = StatusCodes.Status403Forbidden };
        }

        public static string Message
        {
            get { return LanguageHelper.T("You don't have permission to do this.", "ليس لديك صلاحية لتنفيذ هذا الإجراء."); }
        }
    }
}
