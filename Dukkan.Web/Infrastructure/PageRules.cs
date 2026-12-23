using System;
using System.Threading.Tasks;
using System.Web;
using Dukkan.Services.Helpers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;

namespace Dukkan.Web.Infrastructure
{
    /// <summary>What applies to every page, before it is chosen (files under wwwroot are public and skip this).</summary>
    public static class PageRules
    {
        /// <summary>
        /// The visitor's language; headers that let the Back button show a page as it was left and keep other
        /// sites from framing it; and a few words for answers that have no page of their own.
        /// </summary>
        public static void UsePageRules(this IApplicationBuilder app)
        {
            app.Use((context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers.CacheControl = "private";
                    context.Response.Headers.XFrameOptions = "SAMEORIGIN";
                    context.Response.Headers.Remove("Pragma");
                    return Task.CompletedTask;
                });

                LanguageHelper.ApplyLanguage();
                return next(context);
            });

            app.UseStatusCodePages("text/html; charset=utf-8", "<!DOCTYPE html><title>{0}</title><h1>{0}</h1>");
        }

        /// <summary>Only the sign-in pages are open to strangers; any other address, even a wrong one, leads there.</summary>
        public static void UseSignInWall(this IApplicationBuilder app)
        {
            app.Use(async (context, next) =>
            {
                if (!context.User.Identity.IsAuthenticated && !context.Request.Path.StartsWithSegments("/Auth", StringComparison.OrdinalIgnoreCase))
                {
                    string query = context.Request.QueryString.Value;
                    context.Response.Redirect("/Auth/Login?ReturnUrl=" + HttpUtility.UrlEncode(context.Request.GetEncodedPathAndQuery()) +
                                              (query.Length > 1 ? "&" + query.Substring(1) : ""));
                    return;
                }

                await next(context);

                // opening an address that only accepts forms: "not found", like any other wrong address
                if (context.Response.StatusCode == StatusCodes.Status405MethodNotAllowed && !context.Response.HasStarted)
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
            });
        }
    }
}
