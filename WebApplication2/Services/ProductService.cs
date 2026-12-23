using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using WebApplication2.Helpers;
using WebApplication2.Models.Data;
using WebApplication2.Models.Entities;
using WebApplication2.Models.ViewModels;
using WebApplication2.Services.Common;

namespace WebApplication2.Services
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
        public decimal Price { get; set; }
        public int Stock { get; set; }
        public Guid CategoryId { get; set; }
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
        public IEnumerable<SelectListItem> GetCategoryList(Guid? selectedId)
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
                .Select(p => new { p.Id, p.NameEn, p.NameAr, p.Price, p.StockQuantity, p.CategoryId })
                .ToList()
                .Select(p => new PosProduct
                {
                    Id = p.Id,
                    Name = ar ? p.NameAr : p.NameEn,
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

            db.Products.Add(new Product
            {
                NameEn = model.NameEn,
                NameAr = model.NameAr,
                CategoryId = model.CategoryId.Value,
                Price = model.Price,
                CostPrice = model.CostPrice,
                StockQuantity = model.StockQuantity,
                Description = model.Description
            });
            db.SaveChanges();

            return ServiceResult.Ok();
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

            product.NameEn = model.NameEn;
            product.NameAr = model.NameAr;
            product.CategoryId = model.CategoryId.Value;
            product.Price = model.Price;
            product.CostPrice = model.CostPrice;
            product.StockQuantity = model.StockQuantity;
            product.Description = model.Description;
            db.SaveChanges();

            return ServiceResult.Ok();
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
                    new ExcelColumn(Resources.Labels.ProductCategory),
                    new ExcelColumn(Resources.Labels.ProductPrice, ExcelExportHelper.MoneyFormat),
                    new ExcelColumn(Resources.Labels.ProductStock),
                    new ExcelColumn(Resources.Labels.ProductDescription),
                    new ExcelColumn(LanguageHelper.T("Added on", "تاريخ الإضافة"), ExcelExportHelper.DateFormat)
                },
                Rows = rows.Select(r => new object[]
                {
                    r.NameEn, r.NameAr, r.Category, r.Price, r.StockQuantity, r.Description, AppTime.ToLocal(r.CreatedOn)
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
