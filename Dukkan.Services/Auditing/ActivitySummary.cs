using System.Collections.Generic;
using System.Linq;
using Dukkan.Data.Auditing;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;

namespace Dukkan.Services.Auditing
{
    /// <summary>One piece of a summary line: "Label: value", or "Label: old → new" for a change.</summary>
    public class SummaryPart
    {
        public string Label { get; set; }
        public string Value { get; set; }
        public string Old { get; set; }
        public bool IsChange { get; set; }

        /// <summary>A page address (printed left to right in the code font).</summary>
        public bool IsPath { get; set; }
    }

    /// <summary>
    /// An action told in a few short lines, for the printed activity log: a sale as its customer,
    /// total and items rather than ten separate rows; a change as its old and new values.
    /// </summary>
    public static class ActivitySummary
    {
        public static List<List<SummaryPart>> Lines(ActivityGroup g)
        {
            var m = g.Main;
            var lines = new List<List<SummaryPart>>();

            if (m.EntityType == "Invoice" && m.Action == AuditActions.Create)
            {
                var first = new List<SummaryPart>();
                Add(first, "Customer", m);
                Add(first, "TotalAmount", m);
                var discount = Find(m, "InvoiceDiscountPct");
                if (discount != null && discount.New != null && discount.New.Trim('0', '.') != "")
                    first.Add(new SummaryPart { Label = AuditText.Field("InvoiceDiscountPct"), Value = discount.New });

                var items = g.Related.Where(r => r.EntityType == "InvoiceItem").ToList();
                first.Add(new SummaryPart { Value = T(items.Count + (items.Count == 1 ? " line" : " lines"), items.Count == 1 ? "صنف واحد" : items.Count + " أصناف") });
                lines.Add(first);

                if (items.Any())
                    lines.Add(items.Select(r => new SummaryPart { Value = ItemText(r) }).ToList());
            }
            else if (AuditText.ShowsChanges(m.Action))
            {
                foreach (var c in m.Changes)
                    lines.Add(new List<SummaryPart> { Change(c) });

                int stock = g.Related.Count(r => r.EntityType == "Product");
                if (m.Action == AuditActions.Cancel && stock > 0)
                    lines.Add(One(T("Stock returned for " + stock + (stock == 1 ? " product" : " products"), stock == 1 ? "إرجاع مخزون منتج واحد" : "إرجاع مخزون " + stock + " منتجات")));
            }
            else if (m.Action == AuditActions.Create && m.Changes.Any())
            {
                lines.Add(m.Changes.Select(c => new SummaryPart { Label = AuditText.Field(c.Field), Value = AuditText.Value(c.Field, c.New) }).ToList());
            }
            else if (m.EntityType == null)
            {
                var note = AuditText.Note(m.Action, m.Label, m.UserId.HasValue);
                if (note != null)
                    lines.Add(new List<SummaryPart> { new SummaryPart { Value = note, IsPath = AuditText.NoteIsPath(m.Action) } });
            }

            // a role's permissions, added or removed in the same save
            var permissions = g.Related.Where(r => r.EntityType == "RolePermission").ToList();
            if (permissions.Any())
            {
                lines.Add(new List<SummaryPart>
                {
                    new SummaryPart
                    {
                        Label = T("Permissions", "الصلاحيات"),
                        Value = string.Join(", ", permissions.Select(r =>
                            (r.Action == AuditActions.Delete ? "− " : "+ ") + AuditText.PermissionName(PermissionKey(r))))
                    }
                });
            }

            // a stock change made by a sale or a cancellation
            if (g.Context != null)
            {
                lines.Add(new List<SummaryPart>
                {
                    new SummaryPart
                    {
                        Label = g.Context.Action == AuditActions.Cancel ? T("While cancelling", "أثناء إلغاء") : T("While selling", "أثناء بيع"),
                        Value = g.Context.Label
                    }
                });
            }

            return lines;
        }

        /// <summary>Where a sign-in or refusal came from (IP address and device); empty for other actions.</summary>
        public static string Origin(ActivityGroup g)
        {
            var m = g.Main;
            if (!AuditText.SecurityActions.Contains(m.Action))
                return null;

            var parts = new[] { m.Ip, m.Device }.Where(p => !string.IsNullOrEmpty(p)).ToList();
            return parts.Any() ? string.Join(" · ", parts) : null;
        }

        private static void Add(List<SummaryPart> line, string field, ActivityEntry m)
        {
            var c = Find(m, field);
            if (c != null)
                line.Add(new SummaryPart { Label = AuditText.Field(field), Value = AuditText.Value(field, c.New) });
        }

        private static SummaryPart Change(AuditChange c)
        {
            return new SummaryPart
            {
                Label = string.IsNullOrEmpty(c.Field) ? null : AuditText.Field(c.Field),
                Old = c.Old == null ? null : AuditText.Value(c.Field, c.Old),
                Value = AuditText.Value(c.Field, c.New),
                IsChange = c.Old != null
            };
        }

        private static List<SummaryPart> One(string text)
        {
            return new List<SummaryPart> { new SummaryPart { Value = text } };
        }

        private static AuditChange Find(ActivityEntry e, string field)
        {
            return e.Changes.FirstOrDefault(c => c.Field == field);
        }

        // "Popcorn ×4"
        private static string ItemText(ActivityEntry line)
        {
            var name = Find(line, "ProductName");
            var qty = Find(line, "Quantity");
            return (name != null ? name.New : line.Label) + (qty != null ? " ×" + qty.New : "");
        }

        // the permission's key: stored as a change when added, in the label ("Role · key") when removed
        private static string PermissionKey(ActivityEntry r)
        {
            var c = Find(r, "Permission");
            if (c != null) return c.New;

            var label = r.Label ?? "";
            int dot = label.LastIndexOf(" · ", System.StringComparison.Ordinal);
            return dot > 0 ? label.Substring(dot + 3) : label;
        }

        private static string T(string en, string ar)
        {
            return LanguageHelper.T(en, ar);
        }
    }
}
