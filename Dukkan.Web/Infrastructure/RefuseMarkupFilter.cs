using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Dukkan.Web.Infrastructure
{
    /// <summary>
    /// Refuses text that looks like HTML, in forms and addresses. Pages encode what they show anyway:
    /// this is a second barrier, which ASP.NET had built in before ASP.NET Core.
    /// </summary>
    public sealed class RefuseMarkupFilter : IAsyncResourceFilter
    {
        public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
        {
            var request = context.HttpContext.Request;
            bool refused = request.Query.Any(q => q.Value.Any(LooksLikeMarkup));

            if (!refused && request.HasFormContentType)
                refused = (await request.ReadFormAsync()).Any(f => f.Value.Any(LooksLikeMarkup));

            if (refused)
                context.Result = ErrorPage.Result(StatusCodes.Status400BadRequest);
            else
                await next();
        }

        // "<b", "</", "<!", "<?" and "&#"; but not "5 < 10" or "a & b"
        private static bool LooksLikeMarkup(string text)
        {
            for (int i = 0; text != null && i < text.Length - 1; i++)
            {
                char after = text[i + 1];
                if (text[i] == '<' && (char.IsAsciiLetter(after) || after == '!' || after == '/' || after == '?') || text[i] == '&' && after == '#')
                    return true;
            }
            return false;
        }
    }
}
