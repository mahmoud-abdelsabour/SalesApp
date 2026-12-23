using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace Dukkan.Web.Infrastructure
{
    /// <summary>The "something went wrong" page.</summary>
    public static class ErrorPage
    {
        public static ViewResult Result(int status)
        {
            return new ViewResult { ViewName = "~/Views/Shared/Error.cshtml", StatusCode = status };
        }

        /// <summary>For errors nobody handled.</summary>
        public static Task Show(HttpContext context)
        {
            return Result(StatusCodes.Status500InternalServerError)
                .ExecuteResultAsync(new ActionContext(context, new RouteData(), new ActionDescriptor()));
        }
    }

    /// <summary>A form without its security token gets the error page instead of an empty one.</summary>
    public sealed class RefusedFormFilter : IAlwaysRunResultFilter
    {
        public void OnResultExecuting(ResultExecutingContext context)
        {
            if (context.Result is IAntiforgeryValidationFailedResult)
                context.Result = ErrorPage.Result(StatusCodes.Status400BadRequest);
        }

        public void OnResultExecuted(ResultExecutedContext context)
        {
        }
    }
}
