using System;

namespace WebApplication2.Models.ViewModels
{
    /// <summary>One deleted record on the recycle bin page.</summary>
    public class RecycleBinItem
    {
        public Guid Id { get; set; }
        public string Type { get; set; }
        public string Name { get; set; }

        /// <summary>A product's category or a customer's phone.</summary>
        public string Sub { get; set; }

        /// <summary>Egypt time.</summary>
        public DateTime? DeletedOn { get; set; }
        public Guid? DeletedById { get; set; }
        public string DeletedByName { get; set; }
    }
}
