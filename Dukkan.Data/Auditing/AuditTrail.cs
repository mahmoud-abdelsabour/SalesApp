using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Newtonsoft.Json;
using Dukkan.Data.Entities;
using Dukkan.Data.Security;

namespace Dukkan.Data.Auditing
{
    /// <summary>
    /// Turns the pending changes of a save into AuditLog rows, in two steps: <see cref="Capture"/>
    /// before saving, while the old values are still known, and <see cref="Build"/> after saving,
    /// when new records have their links to each other filled in.
    /// </summary>
    public static class AuditTrail
    {
        private const string Hidden = "\u2022\u2022\u2022\u2022";

        /// <summary>A change seen before saving.</summary>
        public class Pending
        {
            internal BaseModel Entity;
            internal string Action;
            internal List<Change> Changes;
        }

        internal class Change
        {
            [JsonProperty("field")]
            public string Field;
            [JsonProperty("old")]
            public string Old;
            [JsonProperty("new")]
            public string New;
        }

        // filled in by the system, or meaningless to a reader
        private static readonly HashSet<string> Ignored = new HashSet<string>
        {
            "Id", "CreatedOn", "CreatedBy", "ModifiedOn", "ModifiedBy", "DeletedOn", "DeletedBy", "IsDeleted", "RowVersion",
            "ClosedBy"   // of a shift: the user of the log row itself
        };

        /// <summary>Call after ModelStamper, so that a delete already looks like IsDeleted being set.</summary>
        public static List<Pending> Capture(AppDbContext db)
        {
            var pending = new List<Pending>();

            foreach (var entry in db.ChangeTracker.Entries<BaseModel>().ToList())
            {
                if (entry.State == EntityState.Added)
                {
                    pending.Add(new Pending { Entity = entry.Entity, Action = AuditActions.Create });
                }
                else if (entry.State == EntityState.Modified)
                {
                    var changes = Differences(db, entry);
                    var deleted = entry.Property(e => e.IsDeleted);

                    if (deleted.IsModified && deleted.OriginalValue != deleted.CurrentValue)
                        pending.Add(new Pending { Entity = entry.Entity, Action = deleted.CurrentValue ? AuditActions.Delete : AuditActions.Restore, Changes = changes });
                    else if (changes.Count > 0)
                        pending.Add(new Pending { Entity = entry.Entity, Action = ActionFor(entry.Entity, changes), Changes = changes });
                }
            }

            return pending;
        }

        public static List<AuditLog> Build(AppDbContext db, IEnumerable<Pending> pending)
        {
            var rows = new List<AuditLog>();

            foreach (var item in pending)
            {
                var entity = item.Entity;
                var row = Audit.New(item.Action);

                row.UserId = CurrentUser.Id;
                row.UserName = Audit.Cut(CurrentUser.Name, AuditLog.NameLength);
                row.EntityType = TypeName(entity);
                row.EntityId = entity.Id;
                SetParent(row, entity);
                row.Label = Audit.Cut(LabelOf(db, entity), AuditLog.LabelLength);

                var changes = item.Action == AuditActions.Create ? NewValues(db, db.Entry(entity)) : item.Changes;
                if (changes != null && changes.Count > 0)
                    row.Changes = JsonConvert.SerializeObject(changes);

                rows.Add(row);
            }

            return rows;
        }

        // the actions people ask about get their own name, so reports needn't read the changed fields
        private static string ActionFor(BaseModel entity, List<Change> changes)
        {
            var invoice = entity as Invoice;
            if (invoice != null && invoice.Status == InvoiceStatus.Cancelled && changes.Any(c => c.Field == "Status"))
                return AuditActions.Cancel;

            if (entity is Shift && changes.Any(c => c.Field == "ClosedOn"))
                return AuditActions.Close;

            var user = entity as User;
            if (user != null && changes.Any(c => c.Field == "IsActive"))
                return user.IsActive ? AuditActions.Activate : AuditActions.Deactivate;

            return AuditActions.Update;
        }

        private static List<Change> Differences(AppDbContext db, EntityEntry<BaseModel> entry)
        {
            var changes = new List<Change>();

            foreach (var property in Recorded(entry))
            {
                if (!property.IsModified || Equals(property.OriginalValue, property.CurrentValue))
                    continue;

                changes.Add(Describe(db, property.Metadata.Name, property.OriginalValue, property.CurrentValue));
            }

            return changes;
        }

        private static List<Change> NewValues(AppDbContext db, EntityEntry entry)
        {
            var entity = (BaseModel)entry.Entity;

            return Recorded(entry)
                .Where(p => !IsImplied(entity, p.Metadata.Name) && p.CurrentValue != null)
                .Select(p => Describe(db, p.Metadata.Name, null, p.CurrentValue))
                .ToList();
        }

        // in the order they are written in the class, which is how people read them (names first)
        private static IEnumerable<PropertyEntry> Recorded(EntityEntry entry)
        {
            return entry.Properties
                .Where(p => !Ignored.Contains(p.Metadata.Name))
                .OrderBy(p => p.Metadata.PropertyInfo.MetadataToken);
        }

        // already told by the row's parent or label
        private static bool IsImplied(BaseModel entity, string property)
        {
            return (entity is InvoiceItem && (property == "InvoiceId" || property == "ProductId")) ||
                   (entity is RolePermission && property == "RoleId") ||
                   (entity is CashMovement && (property == "ShiftId" || property == "InvoiceId"));
        }

        private static Change Describe(AppDbContext db, string name, object before, object after)
        {
            // the log says that a password changed, never what it was or became
            if (name == "PasswordEncrypted")
                return new Change { Field = "Password", Old = before == null ? null : Hidden, New = Hidden };

            // links are shown by name ("Category: Groceries"), not by id
            if (name == "CategoryId" || name == "CustomerId" || name == "RoleId" || name == "ProductId" || name == "InvoiceId" || name == "ShiftId" || name == "UserId")
            {
                string type = name.Substring(0, name.Length - 2);
                return new Change { Field = type, Old = NameOf(db, type, before as Guid?), New = NameOf(db, type, after as Guid?) };
            }

            return new Change { Field = name, Old = Text(before), New = Text(after) };
        }

        private static string Text(object value)
        {
            if (value == null) return null;
            if (value is DateTime) return ((DateTime)value).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static string TypeName(BaseModel entity)
        {
            return entity.GetType().Name;
        }

        private static void SetParent(AuditLog row, BaseModel entity)
        {
            var line = entity as InvoiceItem;
            if (line != null)
            {
                row.ParentType = "Invoice";
                row.ParentId = line.InvoiceId;
            }

            var movement = entity as CashMovement;
            if (movement != null)
            {
                row.ParentType = "Shift";
                row.ParentId = movement.ShiftId;
            }

            var permission = entity as RolePermission;
            if (permission != null)
            {
                row.ParentType = "Role";
                row.ParentId = RoleOf(permission);
            }
        }

        // a permission added through its role's list may only know the role by reference
        private static Guid RoleOf(RolePermission permission)
        {
            return permission.RoleId == Guid.Empty && permission.Role != null ? permission.Role.Id : permission.RoleId;
        }

        private static string LabelOf(AppDbContext db, BaseModel entity)
        {
            var line = entity as InvoiceItem;
            if (line != null)
                return NameOf(db, "Invoice", line.InvoiceId) + " \u00b7 " + line.ProductName;

            var permission = entity as RolePermission;
            if (permission != null)
                return NameOf(db, "Role", RoleOf(permission)) + " \u00b7 " + permission.Permission;

            var movement = entity as CashMovement;
            if (movement != null)
                return NameOf(db, "Shift", movement.ShiftId) + " \u00b7 " + (movement.InvoiceId.HasValue ? NameOf(db, "Invoice", movement.InvoiceId) : movement.Reason);

            return OwnName(entity);
        }

        private static string OwnName(BaseModel entity)
        {
            if (entity is User) return ((User)entity).Username;
            if (entity is Role) return ((Role)entity).NameEn;
            if (entity is Category) return ((Category)entity).NameEn;
            if (entity is Product) return ((Product)entity).NameEn;
            if (entity is Customer) return ((Customer)entity).FullName;
            if (entity is Invoice) return ((Invoice)entity).InvoiceNumber;
            if (entity is Shift) return ((Shift)entity).ShiftNumber;
            if (entity is AppSetting) return ((AppSetting)entity).Key;
            return null;
        }

        // the name of a linked record: from what is already loaded, else from the database (deleted ones too)
        private static string NameOf(AppDbContext db, string type, Guid? id)
        {
            if (!id.HasValue)
                return null;

            var loaded = db.ChangeTracker.Entries<BaseModel>()
                .Select(e => e.Entity)
                .FirstOrDefault(e => e.Id == id.Value && TypeName(e) == type);
            if (loaded != null)
                return OwnName(loaded);

            var key = id.Value;
            using (db.IncludeDeleted())
            {
                switch (type)
                {
                    case "Category": return db.Categories.Where(x => x.Id == key).Select(x => x.NameEn).FirstOrDefault();
                    case "Customer": return db.Customers.Where(x => x.Id == key).Select(x => x.FullName).FirstOrDefault();
                    case "Role": return db.Roles.Where(x => x.Id == key).Select(x => x.NameEn).FirstOrDefault();
                    case "Product": return db.Products.Where(x => x.Id == key).Select(x => x.NameEn).FirstOrDefault();
                    case "Shift": return db.Shifts.Where(x => x.Id == key).Select(x => x.ShiftNumber).FirstOrDefault();
                    case "User": return db.Users.Where(x => x.Id == key).Select(x => x.Username).FirstOrDefault();
                    case "Invoice": return db.Invoices.Where(x => x.Id == key).Select(x => x.InvoiceNumber).FirstOrDefault();
                    default: return null;
                }
            }
        }
    }
}
