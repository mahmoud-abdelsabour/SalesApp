using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Dukkan.Data.Helpers;

namespace Dukkan.Data.Entities
{
    /// <summary>
    /// One thing somebody did: a record created, changed or deleted, or an event such as a sign-in
    /// or an export. Rows are only ever added; the app refuses to change or delete them, which is
    /// why this table doesn't inherit BaseModel.
    /// </summary>
    [Table("AuditLogs")]
    [Index(nameof(OccurredOn), Name = "IX_AuditLogs_OccurredOn")]
    [Index(nameof(UserId), nameof(OccurredOn), Name = "IX_AuditLogs_UserId_OccurredOn")]
    [Index(nameof(RequestId), Name = "IX_AuditLogs_RequestId")]
    [Index(nameof(Action), Name = "IX_AuditLogs_Action")]
    [Index(nameof(EntityType), nameof(EntityId), Name = "IX_AuditLogs_Entity")]
    [Index(nameof(ParentType), nameof(ParentId), Name = "IX_AuditLogs_Parent")]
    public class AuditLog
    {
        public const int NameLength = 200;
        public const int LabelLength = 300;
        public const int IpLength = 64;
        public const int BrowserLength = 500;
        public const int UrlLength = 1000;

        public Guid Id { get; set; } = SequentialGuid.NewGuid();

        /// <summary>UTC.</summary>
        public DateTime OccurredOn { get; set; }

        /// <summary>Rows written while handling the same request share it (one sale writes several rows).</summary>
        public Guid RequestId { get; set; }

        /// <summary>Empty when nobody is known (a failed sign-in with an unknown name).</summary>
        public Guid? UserId { get; set; }

        /// <summary>The username at that moment, so the log reads the same after a rename.</summary>
        [MaxLength(NameLength)]
        public string UserName { get; set; }

        /// <summary>One of <see cref="Auditing.AuditActions"/>.</summary>
        [Required]
        [MaxLength(30)]
        public string Action { get; set; }

        [MaxLength(50)]
        public string EntityType { get; set; }

        public Guid? EntityId { get; set; }

        /// <summary>The record this one belongs to (an invoice line's invoice, a permission's role).</summary>
        [MaxLength(50)]
        public string ParentType { get; set; }

        public Guid? ParentId { get; set; }

        /// <summary>A readable name for the record or event.</summary>
        [MaxLength(LabelLength)]
        public string Label { get; set; }

        /// <summary>JSON list of { field, old, new }.</summary>
        public string Changes { get; set; }

        [MaxLength(IpLength)]
        public string IpAddress { get; set; }

        [MaxLength(BrowserLength)]
        public string Browser { get; set; }

        [MaxLength(UrlLength)]
        public string Url { get; set; }
    }
}
