using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;

namespace Dukkan.Web.Helpers
{
    /// <summary>
    /// Reads and writes the login cookie, which holds the username and the session token (see ConcurrentSessions).
    /// It lasts until the browser closes, or as long as a session (Program.cs) without a click.
    /// </summary>
    public static class AuthCookieHelper
    {
        public const string CookieName = ".VTSAuth";

        private const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        private const string TokenClaim = "session";

        /// <summary>The session token stored in the login cookie, or null.</summary>
        public static string GetSessionToken(ClaimsPrincipal user)
        {
            return user.FindFirstValue(TokenClaim);
        }

        public static Task SignIn(HttpContext context, string username, string sessionToken)
        {
            return context.SignInAsync(Scheme, Principal(username, sessionToken));
        }

        /// <summary>Re-issues the current cookie under a new username (same session token and expiry).</summary>
        public static async Task Rename(HttpContext context, string newUsername)
        {
            var current = await context.AuthenticateAsync(Scheme);
            if (current.Succeeded)
                await context.SignInAsync(Scheme, Principal(newUsername, GetSessionToken(current.Principal)), current.Properties);
        }

        public static Task SignOut(HttpContext context)
        {
            return context.SignOutAsync(Scheme);
        }

        private static ClaimsPrincipal Principal(string username, string sessionToken)
        {
            return new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Name, username), new Claim(TokenClaim, sessionToken) }, Scheme));
        }
    }
}
