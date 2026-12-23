using System;
using System.Threading.Tasks;
using Dukkan.Data;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Web.Helpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Dukkan.Web.Filters
{
    /// <summary>Requires a signed-in user whose session is still the current one.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class CustomAuthorizeAttribute : Attribute, IAsyncAuthorizationFilter
    {
        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            if (IsSignedIn(context.HttpContext))
                return;

            // Drop a stale login cookie (e.g. its session was taken over or expired);
            // otherwise Login would see an "authenticated" user and redirect back here forever.
            await AuthCookieHelper.SignOut(context.HttpContext);
            context.Result = new RedirectResult("~/Auth/Login");
        }

        private static bool IsSignedIn(HttpContext context)
        {
            if (!context.User.Identity.IsAuthenticated)
                return false;

            try
            {
                // The cookie is only valid while its session row exists (single-session control)
                using (var db = new AppDbContext())
                {
                    var userId = new SessionService(db).ValidateAndTouch(AuthCookieHelper.GetSessionToken(context.User));
                    if (!userId.HasValue)
                        return false;

                    // every change saved during this request is stamped with this user
                    CurrentUser.Set(userId.Value, context.User.Identity.Name);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
