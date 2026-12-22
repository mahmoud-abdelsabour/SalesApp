using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Web;
using WebApplication2.Models.Data;
using WebApplication2.Models.Entities;

namespace WebApplication2.Security
{
    /// <summary>
    /// What the signed-in user may do. Loaded from their role once per request, so a role change
    /// applies on the user's next click.
    /// </summary>
    public class UserAccess
    {
        private const string ItemKey = "UserAccess";

        private readonly HashSet<string> keys;
        private readonly bool everything;

        private UserAccess(IEnumerable<string> permissions, bool everything, Guid roleId)
        {
            keys = new HashSet<string>(permissions, StringComparer.Ordinal);
            this.everything = everything;
            RoleId = roleId;

            foreach (var rule in Permissions.Implies)
                if (keys.Contains(rule.Key))
                    keys.Add(rule.Value);
        }

        /// <summary>The signed-in user's name.</summary>
        public string Username { get; private set; }

        /// <summary>The signed-in user's role (empty when nobody is signed in).</summary>
        public Guid RoleId { get; private set; }

        /// <summary>True for the built-in system role, which can do everything.</summary>
        public bool IsAdministrator
        {
            get { return everything; }
        }

        /// <summary>The current request's user (nothing is allowed when nobody is signed in).</summary>
        public static UserAccess Current
        {
            get
            {
                var context = HttpContext.Current;
                var access = context.Items[ItemKey] as UserAccess;
                if (access == null)
                {
                    string username = context.User != null && context.User.Identity.IsAuthenticated ? context.User.Identity.Name : null;
                    using (var db = new AppDbContext())
                        access = ForUser(db, username);
                    context.Items[ItemKey] = access;
                }
                return access;
            }
        }

        public static UserAccess ForUser(AppDbContext db, string username)
        {
            var user = string.IsNullOrEmpty(username)
                ? null
                : db.Users.AsNoTracking().Include(u => u.Role.Permissions)
                    .FirstOrDefault(u => u.Username == username && u.IsActive);

            if (user == null)
                return new UserAccess(Enumerable.Empty<string>(), false, Guid.Empty);

            // A system role (Administrator) always has every permission, including ones added later
            return new UserAccess(user.Role.Permissions.Select(p => p.Permission), user.Role.IsSystem, user.RoleId) { Username = user.Username };
        }

        public bool Has(string permission)
        {
            return everything || keys.Contains(permission);
        }

        public bool HasAny(params string[] permissions)
        {
            return permissions.Any(Has);
        }

        /// <summary>Where to send the user after login: the first page they may open (null if none).</summary>
        public string LandingUrl
        {
            get
            {
                var pages = new[]
                {
                    new[] { Permissions.Dashboard, "~/Home/Index" },
                    new[] { Permissions.Pos, "~/Pos" },
                    new[] { Permissions.InvoicesCreate, "~/Invoices/Create" },
                    new[] { Permissions.InvoicesView, "~/Invoices/Index" },
                    new[] { Permissions.CustomersView, "~/Customers/Index" },
                    new[] { Permissions.ProductsView, "~/Products/Index" },
                    new[] { Permissions.CategoriesView, "~/Categories/Index" },
                    new[] { Permissions.ReportsOverview, "~/Reports/Index" },
                    new[] { Permissions.ReportsByDate, "~/Reports/ByDate" },
                    new[] { Permissions.ReportsByPeriod, "~/Reports/ByPeriod" },
                    new[] { Permissions.ReportsByCustomer, "~/Reports/ByCustomer" },
                    new[] { Permissions.ReportsByProduct, "~/Reports/ByProduct" },
                    new[] { Permissions.ReportsByCategory, "~/Reports/ByCategory" },
                    new[] { Permissions.ReportsProfit, "~/Reports/Profit" },
                    new[] { Permissions.ReportsInventory, "~/Reports/Inventory" },
                    new[] { Permissions.UsersManage, "~/Users/Index" },
                    new[] { Permissions.RolesManage, "~/Roles/Index" },
                    new[] { Permissions.SettingsManage, "~/Settings/Index" },
                    new[] { Permissions.ActivityView, "~/Activity" },
                    new[] { Permissions.RecycleBin, "~/RecycleBin" }
                };

                var first = pages.FirstOrDefault(p => Has(p[0]));
                return first == null ? null : first[1];
            }
        }
    }
}
