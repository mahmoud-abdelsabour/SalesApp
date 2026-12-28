using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Dukkan.Data;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Services.Common;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;

namespace Dukkan.Services
{
    /// <summary>A product as offered on the invoice form.</summary>
    public class ProductOption
    {
        public Guid Id { get; set; }
        public string Text { get; set; }
        public decimal Price { get; set; }
        public int Stock { get; set; }
    }

    /// <summary>A product tile on the cashier screen.</summary>
    public class PosProduct
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Barcode { get; set; }
        public decimal Price { get; set; }
        public int Stock { get; set; }
        public Guid CategoryId { get; set; }
    }

    /// <summary>A product on the labels page; one without a barcode has no symbol.</summary>
    public class LabelProduct
    {
        public Guid Id { get; set; }
        public string NameEn { get; set; }
        public string NameAr { get; set; }
        public Guid CategoryId { get; set; }
        public decimal Price { get; set; }
        public int Stock { get; set; }
        public string Barcode { get; set; }
        public BarcodeSymbol Symbol { get; set; }
    }

    public class ProductService
    {
        private const int PageSize = 15;
        private static string DuplicateNameError
        {
            get { return LanguageHelper.T("A product with this name already exists in this category.", "يوجد منتج بهذا الاسم في هذه الفئة بالفعل."); }
        }

        private readonly AppDbContext db;
        private readonly CategoryService categories;

        public ProductService(AppDbContext db, CategoryService categories)
        {
            this.db = db;
            this.categories = categories;
        }

        public PagedResult<ProductViewModel> GetPage(Guid? categoryId, int page)
        {
            var query = Matching(categoryId)
                .Select(p => new ProductViewModel
                {
                    Id = p.Id,
                    NameEn = p.NameEn,
                    NameAr = p.NameAr,
                    Barcode = p.Barcode,
                    CategoryId = p.CategoryId,
                    CategoryName = p.Category.NameEn,
                    Price = p.Price,
                    StockQuantity = p.StockQuantity,
                    Description = p.Description,
                })
                .OrderBy(p => p.NameEn);

            return PagedResult<ProductViewModel>.Create(query, page, PageSize);
        }

        /// <summary>Category drop-down for the list filter.</summary>
        public IEnumerable<Option> GetCategoryList(Guid? selectedId)
        {
            return categories.GetSelectList(selectedId);
        }

        /// <summary>Active products (optionally one category) with price and stock, for the invoice form.</summary>
        public List<ProductOption> GetActiveOptions(Guid? categoryId)
        {
            return Matching(categoryId)
                .OrderBy(p => p.NameEn)
                .Select(p => new ProductOption
                {
                    Id = p.Id,
                    Text = p.NameEn,
                    Price = p.Price,
                    Stock = p.StockQuantity
                })
                .ToList();
        }

        /// <summary>Every active product (name in the current language), loaded once by the cashier screen.</summary>
        public List<PosProduct> GetPosCatalog()
        {
            bool ar = LanguageHelper.IsArabic();

            return Matching(null)
                .OrderBy(p => p.NameEn)
                .Select(p => new { p.Id, p.NameEn, p.NameAr, p.Barcode, p.Price, p.StockQuantity, p.CategoryId })
                .ToList()
                .Select(p => new PosProduct
                {
                    Id = p.Id,
                    Name = ar ? p.NameAr : p.NameEn,
                    Barcode = p.Barcode,
                    Price = p.Price,
                    Stock = p.StockQuantity,
                    CategoryId = p.CategoryId
                })
                .ToList();
        }

        /// <summary>Empty create form with its category drop-down.</summary>
        public ProductViewModel NewForm()
        {
            var model = new ProductViewModel();
            FillCategories(model);
            return model;
        }

        /// <summary>The product for editing (with categories), or null when it doesn't exist / was deleted.</summary>
        public ProductViewModel GetForEdit(Guid id)
        {
            var product = db.Products.FirstOrDefault(p => p.Id == id);
            if (product == null)
                return null;

            var model = new ProductViewModel
            {
                Id = product.Id,
                NameEn = product.NameEn,
                NameAr = product.NameAr,
                Barcode = product.Barcode,
                CategoryId = product.CategoryId,
                Price = product.Price,
                CostPrice = product.CostPrice,
                StockQuantity = product.StockQuantity,
                Description = product.Description
            };
            FillCategories(model);
            return model;
        }

        /// <summary>Re-fills the category drop-down when a form is shown again after an error.</summary>
        public void FillCategories(ProductViewModel model)
        {
            model.Categories = categories.GetSelectList(model.CategoryId);
        }

        public ServiceResult Create(ProductViewModel model)
        {
            if (!CategoryExists(model.CategoryId))
                return ServiceResult.Fail(Resources.Labels.SelectCategory, "CategoryId");
            if (NameExistsInCategory(model, null))
                return ServiceResult.Fail(DuplicateNameError, "NameEn");

            string barcode = BarcodeHelper.Clean(model.Barcode) ?? NewBarcode();
            var refused = CheckBarcode(barcode, null);
            if (refused != null)
                return refused;

            db.Products.Add(new Product
            {
                NameEn = model.NameEn,
                NameAr = model.NameAr,
                Barcode = barcode,
                CategoryId = model.CategoryId.Value,
                Price = model.Price,
                CostPrice = model.CostPrice,
                StockQuantity = model.StockQuantity,
                Description = model.Description
            });
            return Save();
        }

        public ServiceResult Update(Guid id, ProductViewModel model)
        {
            if (!CategoryExists(model.CategoryId))
                return ServiceResult.Fail(Resources.Labels.SelectCategory, "CategoryId");
            if (NameExistsInCategory(model, id))
                return ServiceResult.Fail(DuplicateNameError, "NameEn");

            var product = db.Products.FirstOrDefault(p => p.Id == id);
            if (product == null)
                return ServiceResult.NotFound();

            string barcode = BarcodeHelper.Clean(model.Barcode) ?? NewBarcode();
            var refused = CheckBarcode(barcode, id);
            if (refused != null)
                return refused;

            product.NameEn = model.NameEn;
            product.NameAr = model.NameAr;
            product.Barcode = barcode;
            product.CategoryId = model.CategoryId.Value;
            product.Price = model.Price;
            product.CostPrice = model.CostPrice;
            product.StockQuantity = model.StockQuantity;
            product.Description = model.Description;
            return Save();
        }

        /// <summary>Soft delete: past invoices and reports keep the product.</summary>
        public ServiceResult Delete(Guid id)
        {
            var product = db.Products.FirstOrDefault(p => p.Id == id);
            if (product == null)
                return ServiceResult.Fail(LanguageHelper.T("Product not found.", "المنتج غير موجود."));

            product.IsDeleted = true;
            db.SaveChanges();
            return ServiceResult.Ok(Resources.Labels.DeleteSuccess);
        }

        /// <summary>Every matching product, for the Excel / PDF exports (no paging).</summary>
        public TableReport BuildTable(Guid? categoryId)
        {
            var rows = Matching(categoryId)
                .OrderBy(p => p.NameEn)
                .Select(p => new
                {
                    p.NameEn,
                    p.NameAr,
                    p.Barcode,
                    Category = p.Category.NameEn,
                    p.Price,
                    p.StockQuantity,
                    p.Description,
                    p.CreatedOn
                })
                .ToList();

            return new TableReport
            {
                Title = Resources.Labels.Products,
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(Resources.Labels.ProductNameEn),
                    new ExcelColumn(Resources.Labels.ProductNameAr),
                    new ExcelColumn(LanguageHelper.T("Barcode", "الباركود")),
                    new ExcelColumn(Resources.Labels.ProductCategory),
                    new ExcelColumn(Resources.Labels.ProductPrice, ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(Resources.Labels.ProductStock),
                    new ExcelColumn(Resources.Labels.ProductDescription),
                    new ExcelColumn(LanguageHelper.T("Added on", "تاريخ الإضافة"), ExcelExportHelper.DateFormat)
                },
                Rows = rows.Select(r => new object[]
                {
                    r.NameEn, r.NameAr, r.Barcode, r.Category, r.Price, r.StockQuantity, r.Description, AppTime.ToLocal(r.CreatedOn)
                }).ToList()
            };
        }

        // Products, optionally in one category (shared by the list and the exports)
        private IQueryable<Product> Matching(Guid? categoryId)
        {
            var query = db.Products.AsQueryable();

            if (categoryId.HasValue)
                query = query.Where(p => p.CategoryId == categoryId.Value);

            return query;
        }

        // ---------- labels ----------

        public List<LabelProduct> GetForLabels()
        {
            var items = Matching(null).OrderBy(p => p.NameEn)
                .Select(p => new LabelProduct
                {
                    Id = p.Id,
                    NameEn = p.NameEn,
                    NameAr = p.NameAr,
                    CategoryId = p.CategoryId,
                    Price = p.Price,
                    Stock = p.StockQuantity,
                    Barcode = p.Barcode
                })
                .ToList();

            foreach (var item in items.Where(p => p.Barcode != null))
                item.Symbol = BarcodeSymbol.For(item.Barcode);
            return items;
        }

        /// <summary>Every product without a barcode gets one of the shop's own.</summary>
        public ServiceResult GiveStoreCodes()
        {
            var without = db.Products.Where(p => p.Barcode == null).ToList();
            var given = new HashSet<string>();
            foreach (var product in without)
            {
                do product.Barcode = NewBarcode();
                while (!given.Add(product.Barcode));
            }

            var result = Save();
            return result.Success ? ServiceResult.Ok(LanguageHelper.T(
                "Products given a store code: " + without.Count, "عدد المنتجات التي حصلت على كود المتجر: " + without.Count)) : result;
        }

        // a code no product has had, not even a deleted one: its label may still be on a shelf
        private string NewBarcode()
        {
            using (db.IncludeDeleted())
            {
                string code;
                do code = BarcodeHelper.NewStoreCode();
                while (db.Products.Any(p => p.Barcode == code));
                return code;
            }
        }

        // null when this product may have the barcode
        private ServiceResult CheckBarcode(string barcode, Guid? excludeId)
        {
            if (!BarcodeHelper.IsValid(barcode))
                return ServiceResult.Fail(LanguageHelper.T(
                    "A barcode has 4 to 50 English letters, digits or the signs - . _ / + $ % :",
                    "يتكون الباركود من 4 إلى 50 حرفاً إنجليزياً أو رقماً أو العلامات - . _ / + $ % :"), "Barcode");

            string otherForm = BarcodeHelper.OtherForm(barcode) ?? barcode;
            var other = db.Products.FirstOrDefault(p => (p.Barcode == barcode || p.Barcode == otherForm) && (!excludeId.HasValue || p.Id != excludeId.Value));
            return other == null ? null : ServiceResult.Fail(LanguageHelper.T(
                "Another product has this barcode: " + other.NameEn + ".",
                "منتج آخر له هذا الباركود: " + other.NameAr + "."), "Barcode");
        }

        private ServiceResult Save()
        {
            try
            {
                db.SaveChanges();
                return ServiceResult.Ok();
            }
            catch (DbUpdateException ex) when (DatabaseErrors.IsDuplicateKey(ex))
            {
                // somebody gave it to another product a moment ago
                return ServiceResult.Fail(LanguageHelper.T("Another product has this barcode.", "منتج آخر له هذا الباركود."), "Barcode");
            }
        }

        private bool CategoryExists(Guid? categoryId)
        {
            return categoryId.HasValue && db.Categories.Any(c => c.Id == categoryId.Value);
        }

        private bool NameExistsInCategory(ProductViewModel model, Guid? excludeId)
        {
            var categoryId = model.CategoryId.GetValueOrDefault();
            return db.Products.Any(p =>
                p.NameEn.ToLower() == model.NameEn.ToLower() &&
                p.CategoryId == categoryId &&
                (!excludeId.HasValue || p.Id != excludeId.Value));
        }
    }
}
