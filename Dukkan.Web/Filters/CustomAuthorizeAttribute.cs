using System.Web;
using System.Web.Mvc;
using System.Web.Security;
using Dukkan.Data;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Web.Helpers;

namespace Dukkan.Web.Filters
{
    public class CustomAuthorizeAttribute : AuthorizeAttribute
    {
        protected override bool AuthorizeCore(HttpContextBase httpContext)
        {
            // Respect [AllowAnonymous]
            var actionDescriptor = httpContext.Items["ActionDescriptor"] as ActionDescriptor;
            if (actionDescriptor != null)
            {
                bool isAnonymous = actionDescriptor.IsDefined(typeof(AllowAnonymousAttribute), true) ||
                                   actionDescriptor.ControllerDescriptor.IsDefined(typeof(AllowAnonymousAttribute), true);
                if (isAnonymous) return true;
            }

            if (!httpContext.User.Identity.IsAuthenticated)
                return false;

            var ticket = AuthCookieHelper.GetTicket(httpContext.Request);
            if (ticket == null || ticket.Expired) return false;

            try
            {
                // The cookie is only valid while its session row exists (single-session control)
                using (var db = new AppDbContext())
                {
                    var userId = new SessionService(db).ValidateAndTouch(ticket.UserData);
                    if (!userId.HasValue)
                        return false;

                    // every change saved during this request is stamped with this user
                    CurrentUser.Set(userId.Value, httpContext.User.Identity.Name);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        protected override void HandleUnauthorizedRequest(AuthorizationContext filterContext)
        {
            // Drop a stale login cookie (e.g. its session was taken over or expired);
            // otherwise Login would see an "authenticated" user and redirect back here forever.
            FormsAuthentication.SignOut();
            filterContext.Result = new RedirectResult("~/Auth/Login");
        }
    }
}