using System;
using System.Linq;
using Dukkan.Services.Security;
using Dukkan.Web.Security;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Dukkan.Web.Filters
{
    /// <summary>
    /// Requires the signed-in user to have at least one of the listed permissions.
    /// On a controller it covers every action; on an action it replaces the controller's rule.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public class PermissionAttribute : Attribute, IAuthorizationFilter, IOrderedFilter
    {
        /// <summary>For actions every signed-in user may use (such as changing their own password).</summary>
        public const string AnySignedInUser = "*";

        private readonly string[] anyOf;

        public PermissionAttribute(params string[] anyOf)
        {
            this.anyOf = anyOf;
        }

        /// <summary>After [CustomAuthorize] has confirmed the login (0) and [ValidateAntiForgeryToken] the form (1000).</summary>
        public int Order
        {
            get { return 2000; }
        }

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            // the action's own rule is the one that counts
            if (!context.IsEffectivePolicy(this))
                return;

            if (!anyOf.Contains(AnySignedInUser) && !UserAccess.Current.HasAny(anyOf))
                context.Result = AccessDenied.Result(context.HttpContext);
        }
    }
}
