using System;
using Dukkan.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Dukkan.Web.Helpers
{
    /// <summary>The current request, for the layers below the website.</summary>
    public sealed class WebRequest : IRequest
    {
        private readonly HttpContext context;

        public WebRequest(HttpContext context)
        {
            this.context = context;
        }

        public string IpAddress
        {
            get
            {
                var address = context.Connection.RemoteIpAddress;
                return address == null ? null : (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
            }
        }

        public string Browser
        {
            get { return context.Request.Headers.UserAgent; }
        }

        public string Url
        {
            get { return context.Features.Get<IHttpRequestFeature>().RawTarget; }
        }

        public string Username
        {
            get { return context.User.Identity.IsAuthenticated ? context.User.Identity.Name : null; }
        }

        public object this[string key]
        {
            get { return context.Items[key]; }
            set { context.Items[key] = value; }
        }

        public string GetCookie(string name)
        {
            return context.Request.Cookies[name];
        }

        public void SetCookie(string name, string value, DateTime expires)
        {
            context.Response.Cookies.Append(name, value, new CookieOptions { Expires = expires });
        }
    }
}
