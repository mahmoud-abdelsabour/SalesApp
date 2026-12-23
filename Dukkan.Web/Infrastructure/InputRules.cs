using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Dukkan.Services.Helpers;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Options;

namespace Dukkan.Web.Infrastructure
{
    /// <summary>
    /// Reads numbers, dates, ids and yes/no values from forms and addresses. Unlike ASP.NET Core's own binders
    /// it refuses "1,500" (is it 1500 or 1.5?) and says which field was left empty.
    /// </summary>
    public sealed class ValueBinderProvider : IModelBinderProvider
    {
        public IModelBinder GetBinder(ModelBinderProviderContext context)
        {
            var type = context.Metadata.UnderlyingOrModelType;
            return type.IsValueType && !context.Metadata.IsComplexType ? new ValueBinder() : null;
        }

        private sealed class ValueBinder : IModelBinder
        {
            public Task BindModelAsync(ModelBindingContext context)
            {
                var value = context.ValueProvider.GetValue(context.ModelName);
                if (value == ValueProviderResult.None)
                    return Task.CompletedTask;

                var metadata = context.ModelMetadata;
                context.ModelState.SetModelValue(context.ModelName, value);

                if (string.IsNullOrWhiteSpace(value.FirstValue))
                {
                    if (metadata.IsReferenceOrNullableType)
                        context.Result = ModelBindingResult.Success(null);
                    else
                        context.ModelState.TryAddModelError(context.ModelName,
                            metadata.ValidatorMetadata.OfType<RequiredAttribute>().First().FormatErrorMessage(metadata.GetDisplayName()));
                    return Task.CompletedTask;
                }

                try
                {
                    context.Result = ModelBindingResult.Success(
                        TypeDescriptor.GetConverter(metadata.UnderlyingOrModelType).ConvertFrom(null, value.Culture, value.FirstValue));
                }
                catch (Exception)
                {
                    context.ModelState.TryAddModelError(context.ModelName,
                        "The value '" + value.FirstValue + "' is not valid for " + metadata.GetDisplayName() + ".");
                }
                return Task.CompletedTask;
            }
        }
    }

    /// <summary>
    /// The messages of the rules that have none of their own, in both languages (.NET only has them in English).
    /// Numbers and other values that can't be empty get the "required" rule here.
    /// </summary>
    public sealed class DefaultMessages : IValidationMetadataProvider
    {
        public static string Required
        {
            get { return LanguageHelper.T("The {0} field is required.", "الحقل {0} مطلوب."); }
        }

        public static string MaxLength
        {
            get { return LanguageHelper.T("The field {0} must be a string or array type with a maximum length of '{1}'.", "يجب أن يحتوي الحقل {0} على نوع سلسلة أو صفيف بطول '{1}' كحد أقصى."); }
        }

        public static string StringLength
        {
            get { return LanguageHelper.T("The field {0} must be a string with a maximum length of {1}.", "يجب أن يكون الحقل {0} سلسلة يبلغ الحد الأقصى لطولها {1}."); }
        }

        public void CreateValidationMetadata(ValidationMetadataProviderContext context)
        {
            var rules = context.ValidationMetadata.ValidatorMetadata;
            var type = context.Key.ModelType;

            if (type.IsValueType && Nullable.GetUnderlyingType(type) == null && !rules.OfType<RequiredAttribute>().Any())
                rules.Add(new RequiredAttribute());

            foreach (var rule in rules.OfType<ValidationAttribute>().Where(r => r.ErrorMessage == null && r.ErrorMessageResourceName == null))
            {
                string message = rule is RequiredAttribute ? nameof(Required)
                    : rule is MaxLengthAttribute ? nameof(MaxLength)
                    : rule is StringLengthAttribute ? nameof(StringLength)
                    : null;
                if (message != null)
                {
                    rule.ErrorMessageResourceType = typeof(DefaultMessages);
                    rule.ErrorMessageResourceName = message;
                }
            }
        }
    }

    /// <summary>Whole numbers are checked in the browser too (ASP.NET Core only does it for decimals).</summary>
    public sealed class WholeNumberRule : IClientModelValidatorProvider, IClientModelValidator
    {
        public void CreateValidators(ClientValidatorProviderContext context)
        {
            if (context.ModelMetadata.UnderlyingOrModelType == typeof(int))
                context.Results.Add(new ClientValidatorItem { Validator = this, IsReusable = true });
        }

        public void AddValidation(ClientModelValidationContext context)
        {
            context.Attributes["data-val"] = "true";
            context.Attributes["data-val-number"] = "The field " + context.ModelMetadata.GetDisplayName() + " must be a number.";
        }
    }

    /// <summary>The form fields' HTML, without a maxlength: too long a text gets a message instead of being cut while pasting.</summary>
    public sealed class HtmlGenerator : DefaultHtmlGenerator
    {
        public HtmlGenerator(IAntiforgery antiforgery, IOptions<MvcViewOptions> options, IModelMetadataProvider metadata,
            IUrlHelperFactory urls, HtmlEncoder encoder, ValidationHtmlAttributeProvider validation)
            : base(antiforgery, options, metadata, urls, encoder, validation)
        {
        }

        protected override void AddMaxLengthAttribute(ViewDataDictionary viewData, TagBuilder field, ModelExplorer model, string name)
        {
        }
    }
}
