using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Dukkan.Data;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Data.Security;
using Dukkan.Services.Common;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;
using Dukkan.Services.Security;

namespace Dukkan.Services
{
    /// <summary>
    /// Deleted products, categories, customers and roles, and bringing them back. A restore is refused
    /// when it would clash with a live record. The audit log records it as "Restored" by itself.
    /// </summary>
    public class RecycleBinService
    {
        private const int PageSize = 15;

        /// <summary>What can be deleted, so what can be here (users are deactivated and invoices cancelled instead).</summary>
        public static readonly string[] Types = { "Product", "Category", "Customer", "Role" };

        private readonly AppDbContext db;
        private readonly UserAccess editor;

        public RecycleBinService(AppDbContext db, UserAccess editor)
        {
            this.db = db;
            this.editor = editor;
        }

        /// <summary>One page of deleted records, latest first; type and search are optional.</summary>
        public PagedResult<RecycleBinItem> GetPage(string type, string search, int page)
        {
            bool ar = LanguageHelper.IsArabic();
            bool any = string.IsNullOrWhiteSpace(search);
            string text = any ? "" : search.Trim();

            using (db.IncludeDeleted())
            {
                var products = db.Products
                    .Where(x => x.IsDeleted && (any || x.NameEn.Contains(text) || x.NameAr.Contains(text)))
                    .Select(x => new RecycleBinItem { Id = x.Id, Type = "Product", Name = ar ? x.NameAr : x.NameEn, Sub = ar ? x.Category.NameAr : x.Category.NameEn, DeletedOn = x.DeletedOn, DeletedById = x.DeletedBy });
                var categories = db.Categories
                    .Where(x => x.IsDeleted && (any || x.NameEn.Contains(text) || x.NameAr.Contains(text)))
                    .Select(x => new RecycleBinItem { Id = x.Id, Type = "Category", Name = ar ? x.NameAr : x.NameEn, Sub = null, DeletedOn = x.DeletedOn, DeletedById = x.DeletedBy });
                var customers = db.Customers
                    .Where(x => x.IsDeleted && (any || x.FullName.Contains(text) || x.Phone.Contains(text)))
                    .Select(x => new RecycleBinItem { Id = x.Id, Type = "Customer", Name = x.FullName, Sub = x.Phone, DeletedOn = x.DeletedOn, DeletedById = x.DeletedBy });
                var roles = db.Roles
                    .Where(x => x.IsDeleted && (any || x.NameEn.Contains(text) || x.NameAr.Contains(text)))
                    .Select(x => new RecycleBinItem { Id = x.Id, Type = "Role", Name = ar ? x.NameAr : x.NameEn, Sub = null, DeletedOn = x.DeletedOn, DeletedById = x.DeletedBy });

                var all = products.Concat(categories).Concat(customers).Concat(roles);
                if (Types.Contains(type))
                    all = all.Where(x => x.Type == type);

                var paged = PagedResult<RecycleBinItem>.Create(all.OrderByDescending(x => x.DeletedOn).ThenBy(x => x.Name), page, PageSize, true);

                // who deleted them, by name
                var ids = paged.Items.Where(x => x.DeletedById.HasValue).Select(x => x.DeletedById.Value).Distinct().ToList();
                var names = db.Users.Where(u => ids.Contains(u.Id)).ToDictionary(u => u.Id, u => u.Username);
                foreach (var item in paged.Items)
                {
                    string name;
                    item.DeletedByName = item.DeletedById.HasValue && names.TryGetValue(item.DeletedById.Value, out name) ? name : CurrentUser.SystemName;
                    if (item.DeletedOn.HasValue)
                        item.DeletedOn = AppTime.ToLocal(item.DeletedOn.Value);
                }

                return paged;
            }
        }

        public ServiceResult Restore(string type, Guid id)
        {
            ServiceResult refused;
            switch (type)
            {
                case "Product": refused = Product(id); break;
                case "Category": refused = Category(id); break;
                case "Customer": refused = Customer(id); break;
                case "Role": refused = Role(id); break;
                default: refused = Gone(); break;
            }
            if (refused != null)
                return refused;

            try
            {
                db.SaveChanges();
            }
            catch (DbUpdateException ex) when (DatabaseErrors.IsDuplicateKey(ex))
            {
                // somebody took the name, phone or barcode a moment ago
                return ServiceResult.Fail(LanguageHelper.T("Another record now uses the same name, phone or barcode.", "يوجد سجل آخر يستخدم الاسم أو الهاتف أو الباركود نفسه الآن."));
            }

            return ServiceResult.Ok(LanguageHelper.T("Restored.", "تمت الاستعادة."));
        }

        // ---------- each kind's own rules: null when it may come back (and is marked so) ----------

        private ServiceResult Product(Guid id)
        {
            var product = Deleted(() => db.Products.FirstOrDefault(p => p.Id == id && p.IsDeleted));
            if (product == null) return Gone();

            if (!db.Categories.Any(c => c.Id == product.CategoryId))
            {
                var category = Deleted(() => db.Categories.FirstOrDefault(c => c.Id == product.CategoryId));
                string name = category == null ? "?" : LanguageHelper.T(category.NameEn, category.NameAr);
                return ServiceResult.Fail(LanguageHelper.T(
                    "Its category \"" + name + "\" is deleted. Restore the category first.",
                    "فئته \"" + name + "\" محذوفة. استعد الفئة أولاً."));
            }
            if (db.Products.Any(p => p.CategoryId == product.CategoryId && p.NameEn == product.NameEn))
                return Clash("A product with this name already exists in its category.", "يوجد منتج بنفس الاسم في فئته.");

            string otherForm = BarcodeHelper.OtherForm(product.Barcode) ?? product.Barcode;
            var other = product.Barcode == null ? null : db.Products.FirstOrDefault(p => p.Barcode == product.Barcode || p.Barcode == otherForm);
            if (other != null)
                return Clash("Another product has the same barcode: " + other.NameEn + ".", "منتج آخر له الباركود نفسه: " + other.NameAr + ".");

            return Back(product);
        }

        private ServiceResult Category(Guid id)
        {
            var category = Deleted(() => db.Categories.FirstOrDefault(c => c.Id == id && c.IsDeleted));
            if (category == null) return Gone();

            if (db.Categories.Any(c => c.NameEn == category.NameEn))
                return Clash("A category with this name already exists.", "توجد فئة بنفس الاسم.");

            return Back(category);
        }

        private ServiceResult Customer(Guid id)
        {
            var customer = Deleted(() => db.Customers.FirstOrDefault(c => c.Id == id && c.IsDeleted));
            if (customer == null) return Gone();

            var other = db.Customers.Where(c => c.Phone == customer.Phone).Select(c => c.FullName).FirstOrDefault();
            if (other != null)
                return Clash("Another customer uses this phone number: " + other + ".", "عميل آخر يستخدم رقم الهاتف نفسه: " + other + ".");

            return Back(customer);
        }

        private ServiceResult Role(Guid id)
        {
            var role = Deleted(() => db.Roles.FirstOrDefault(r => r.Id == id && r.IsDeleted));
            if (role == null) return Gone();

            if (db.Roles.Any(r => r.NameEn == role.NameEn || r.NameAr == role.NameAr))
                return Clash("A role with this name already exists.", "يوجد دور بنفس الاسم.");

            // the permissions deleted together with the role; ones taken from it earlier stay gone
            // (compared inside the database: a time read into C# no longer matches the stored one exactly)
            var permissions = Deleted(() => db.RolePermissions.Where(p => p.RoleId == id && p.IsDeleted && p.DeletedOn == p.Role.DeletedOn).ToList());
            if (!editor.IsAdministrator && permissions.Any(p => !editor.Has(p.Permission)))
                return ServiceResult.Fail(LanguageHelper.T("This role has permissions you don't have.", "لهذا الدور صلاحيات ليست لديك."));

            foreach (var permission in permissions)
                Back(permission);
            return Back(role);
        }

        // ---------- helpers ----------

        private T Deleted<T>(Func<T> read)
        {
            using (db.IncludeDeleted())
                return read();
        }

        private static ServiceResult Back(BaseModel model)
        {
            model.IsDeleted = false;
            return null;
        }

        private static ServiceResult Gone()
        {
            return ServiceResult.Fail(LanguageHelper.T("This record is no longer in the recycle bin.", "لم يعد هذا السجل في سلة المحذوفات."));
        }

        private static ServiceResult Clash(string en, string ar)
        {
            return ServiceResult.Fail(LanguageHelper.T(en, ar));
        }
    }
}
