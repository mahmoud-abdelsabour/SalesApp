using System.Collections.Generic;
using System.Linq;
using Dukkan.Services.Models;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Dukkan.Web.Helpers
{
    public static class OptionExtensions
    {
        /// <summary>The choices in the form the dropdown helpers need.</summary>
        public static IEnumerable<SelectListItem> ToListItems(this IEnumerable<Option> options)
        {
            return options.Select(o => new SelectListItem { Value = o.Value, Text = o.Text, Selected = o.Selected }).ToList();
        }
    }
}
