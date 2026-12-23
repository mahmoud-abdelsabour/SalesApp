using System;
using System.Linq;
using System.Web.Mvc;
using Dukkan.Services.Security;
using Dukkan.Web.Security;

namespace Dukkan.Web.Filters
{
    /// <summary>
    /// Requires the signed-in user to have at least one of the listed permissions.
    /// On a controller it covers every action; on an action it replaces the controller's rule.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public class PermissionAttribute : FilterAttribute, IAuthorizationFilter
    {
        /// <summary>For actions every signed-in user may use (such as changing their own password).</summary>
        public const string AnySignedInUser = "*";

        private readonly string[] anyOf;

        public PermissionAttribute(params string[] anyOf)
        {
            this.anyOf = anyOf;
            Order = 10;   // after [CustomAuthorize] has confirmed the login
        }

        public void OnAuthorization(AuthorizationContext filterContext)
        {
            if (filterContext.Result == null && !anyOf.Contains(AnySignedInUser) && !UserAccess.Current.HasAny(anyOf))
                filterContext.Result = AccessDenied.Result(filterContext.HttpContext);
        }
    }
}
