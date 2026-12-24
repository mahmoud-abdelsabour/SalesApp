using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Dukkan.Data
{
    /// <summary>A record breaks a rule written on its class, such as a text longer than its column. Nothing was saved.</summary>
    public class EntityValidationException : Exception
    {
        public IReadOnlyList<ValidationResult> EntityValidationErrors { get; private set; }

        public EntityValidationException(IReadOnlyList<ValidationResult> errors)
            : base("Validation failed for one or more entities. See 'EntityValidationErrors' property for more details.")
        {
            EntityValidationErrors = errors;
        }

        internal static List<ValidationResult> Check(object entity)
        {
            var errors = new List<ValidationResult>();
            Validator.TryValidateObject(entity, new ValidationContext(entity), errors, true);
            return errors;
        }
    }
}
