using System;
using System.Collections.Generic;
using System.Linq;
using WebApplication2.Helpers;
using System.Web.Mvc;
using WebApplication2.Models.Data;
using WebApplication2.Models.Entities;
using WebApplication2.Models.ViewModels;
using WebApplication2.Services.Common;

namespace WebApplication2.Services
{
    public class CategoryService
    {
        private const int PageSize = 10;

        private readonly AppDbContext db;

        public CategoryService(AppDbContext db)
        {
            this.db = db;
        }

        public PagedResult<CategoryViewModel> GetPage(int page)
        {
            var query = db.Categories
                .Select(c => new CategoryViewModel
                {
                    Id = c.Id,
                    NameEn = c.NameEn,
                    NameAr = c.NameAr,
                    Description = c.Description,
                    ProductCount = c.Products.Count()
                })
                .OrderBy(c => c.NameEn);

            return PagedResult<CategoryViewModel>.Create(query, page, PageSize);
        }

        /// <summary>The category for editing, or null when it doesn't exist / was deleted.</summary>
        public CategoryViewModel Get(Guid id)
        {
            var category = db.Categories.FirstOrDefault(c => c.Id == id);
            if (category == null)
                return null;

            return new CategoryViewModel
            {
                Id = category.Id,
                NameEn = category.NameEn,
                NameAr = category.NameAr,
                Description = category.Description
            };
        }

        public ServiceResult Create(CategoryViewModel model)
        {
            if (NameExists(model.NameEn, null))
                return ServiceResult.Fail(LanguageHelper.T("A category with this English name already exists.", "توجد فئة بهذا الاسم الإنجليزي بالفعل."), "NameEn");

            db.Categories.Add(new Category
            {
                NameEn = model.NameEn,
                NameAr = model.NameAr,
                Description = model.Description
            });
            db.SaveChanges();

            return ServiceResult.Ok();
        }

        public ServiceResult Update(Guid id, CategoryViewModel model)
        {
            if (NameExists(model.NameEn, id))
                return ServiceResult.Fail(LanguageHelper.T("A category with this English name already exists.", "توجد فئة بهذا الاسم الإنجليزي بالفعل."), "NameEn");

            var category = db.Categories.FirstOrDefault(c => c.Id == id);
            if (category == null)
                return ServiceResult.NotFound();

            category.NameEn = model.NameEn;
            category.NameAr = model.NameAr;
            category.Description = model.Description;
            db.SaveChanges();

            return ServiceResult.Ok();
        }

        /// <summary>Soft delete; refused while the category still has active products.</summary>
        public ServiceResult Delete(Guid id)
        {
            var category = db.Categories.FirstOrDefault(c => c.Id == id);
            if (category == null)
                return ServiceResult.Fail(LanguageHelper.T("Category not found.", "الفئة غير موجودة."));

            bool hasProducts = db.Products.Any(p => p.CategoryId == id);
            if (hasProducts)
                return ServiceResult.Fail(LanguageHelper.T("Cannot delete a category that has active products.", "لا يمكن حذف فئة بها منتجات."));

            category.IsDeleted = true;
            db.SaveChanges();

            return ServiceResult.Ok(Resources.Labels.DeleteSuccess);
        }

        /// <summary>Active categories by name (the invoice form's category picker).</summary>
        public List<Category> GetActive()
        {
            return db.Categories.OrderBy(c => c.NameEn).ToList();
        }

        /// <summary>Active categories for drop-downs, with one optionally pre-selected.</summary>
        public IEnumerable<SelectListItem> GetSelectList(Guid? selectedId = null)
        {
            return db.Categories
                .OrderBy(c => c.NameEn)
                .ToList()
                .Select(c => new SelectListItem
                {
                    Value = c.Id.ToString(),
                    Text = c.NameEn,
                    Selected = selectedId.HasValue && c.Id == selectedId.Value
                });
        }

        private bool NameExists(string nameEn, Guid? excludeId)
        {
            return db.Categories.Any(c =>
                c.NameEn.ToLower() == nameEn.ToLower() &&
                (!excludeId.HasValue || c.Id != excludeId.Value));
        }
    }
}
