using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using WebApplication2.Helpers;
using WebApplication2.Models.Data;
using WebApplication2.Models.Entities;
using WebApplication2.Models.ViewModels;
using WebApplication2.Security;
using WebApplication2.Services.Common;

namespace WebApplication2.Services
{
    /// <summary>
    /// Creates and edits roles. Safety rules: system roles can't be changed; nobody but an
    /// administrator can change their own role; you can only grant or remove permissions you hold;
    /// a role that is assigned to users can't be deleted.
    /// </summary>
    public class RoleService
    {
        private const int PageSize = 10;

        private readonly AppDbContext db;
        private readonly UserAccess editor;

        public RoleService(AppDbContext db, UserAccess editor)
        {
            this.db = db;
            this.editor = editor;
        }

        public PagedResult<RoleViewModel> GetPage(int page)
        {
            var query = db.Roles
                .OrderByDescending(r => r.IsSystem).ThenBy(r => r.CreatedOn).ThenBy(r => r.Id)
                .Select(r => new RoleViewModel
                {
                    Id = r.Id,
                    NameEn = r.NameEn,
                    NameAr = r.NameAr,
                    Description = r.Description,
                    IsSystem = r.IsSystem,
                    PermissionCount = r.Permissions.Count(),
                    UserCount = db.Users.Count(u => u.RoleId == r.Id)
                });

            var paged = PagedResult<RoleViewModel>.Create(query, page, PageSize, true);
            foreach (var role in paged.Items)
                role.CanChange = CanChange(role.Id, role.IsSystem);

            return paged;
        }

        /// <summary>The role for editing, or null when it doesn't exist or this user may not change it.</summary>
        public RoleViewModel GetForEdit(Guid id)
        {
            var role = Load(id);
            if (role == null || !CanChange(role.Id, role.IsSystem))
                return null;

            return new RoleViewModel
            {
                Id = role.Id,
                NameEn = role.NameEn,
                NameAr = role.NameAr,
                Description = role.Description,
                Selected = role.Permissions.Select(p => p.Permission).ToList()
            };
        }

        public ServiceResult Create(RoleViewModel model)
        {
            model.Selected = Resolve(model.Selected, new string[0]);

            var invalid = Validate(model, null);
            if (invalid != null)
                return invalid;

            var role = new Role();
            Apply(role, model);
            foreach (var key in model.Selected)
                role.Permissions.Add(new RolePermission { Permission = key });

            db.Roles.Add(role);
            db.SaveChanges();

            return ServiceResult.Ok();
        }

        public ServiceResult Update(Guid id, RoleViewModel model)
        {
            var role = Load(id);
            if (role == null || !CanChange(role.Id, role.IsSystem))
                return ServiceResult.NotFound();

            model.Selected = Resolve(model.Selected, role.Permissions.Select(p => p.Permission).ToList());

            var invalid = Validate(model, id);
            if (invalid != null)
                return invalid;

            Apply(role, model);

            var current = role.Permissions.ToList();
            foreach (var removed in current.Where(p => !model.Selected.Contains(p.Permission)))
                removed.IsDeleted = true;
            foreach (var key in model.Selected.Where(k => current.All(p => p.Permission != k)))
                role.Permissions.Add(new RolePermission { RoleId = id, Permission = key });

            db.SaveChanges();

            return ServiceResult.Ok();
        }

        public ServiceResult Delete(Guid id)
        {
            var role = Load(id);
            if (role == null)
                return ServiceResult.Fail(LanguageHelper.T("Role not found.", "الدور غير موجود."));

            if (!CanChange(role.Id, role.IsSystem))
                return ServiceResult.Fail(LanguageHelper.T("This role can't be deleted.", "لا يمكن حذف هذا الدور."));

            int users = db.Users.Count(u => u.RoleId == id);
            if (users > 0)
                return ServiceResult.Fail(LanguageHelper.T(
                    "This role is assigned to " + users + " user(s). Give them another role first.",
                    "هذا الدور مُسند إلى " + users + " مستخدم. امنحهم دوراً آخر أولاً."));

            foreach (var permission in role.Permissions)
                permission.IsDeleted = true;
            role.IsDeleted = true;
            db.SaveChanges();

            return ServiceResult.Ok(Resources.Labels.DeleteSuccess);
        }

        private Role Load(Guid id)
        {
            return db.Roles.Include(r => r.Permissions).FirstOrDefault(r => r.Id == id);
        }

        private bool CanChange(Guid roleId, bool isSystem)
        {
            return !isSystem && (editor.IsAdministrator || editor.RoleId != roleId);
        }

        // The editor decides only about permissions they hold; the others stay as they were.
        // "Manage" permissions bring their "view" permission with them.
        private List<string> Resolve(IEnumerable<string> ticked, IEnumerable<string> existing)
        {
            var result = new HashSet<string>(existing.Where(k => !editor.Has(k)));
            foreach (var key in (ticked ?? new string[0]).Where(k => Permissions.IsKnown(k) && editor.Has(k)))
                result.Add(key);

            foreach (var rule in Permissions.Implies)
                if (result.Contains(rule.Key))
                    result.Add(rule.Value);

            return Permissions.All.Select(p => p.Key).Where(result.Contains).ToList();
        }

        private ServiceResult Validate(RoleViewModel model, Guid? id)
        {
            string en = (model.NameEn ?? "").Trim(), arName = (model.NameAr ?? "").Trim();

            if (en.Length == 0)
                return ServiceResult.Fail(LanguageHelper.T("Enter the English name.", "أدخل الاسم بالإنجليزية."), "NameEn");
            if (arName.Length == 0)
                return ServiceResult.Fail(LanguageHelper.T("Enter the Arabic name.", "أدخل الاسم بالعربية."), "NameAr");
            if (db.Roles.Any(r => r.NameEn == en && (!id.HasValue || r.Id != id.Value)))
                return ServiceResult.Fail(LanguageHelper.T("A role with this English name already exists.", "يوجد دور بنفس الاسم الإنجليزي."), "NameEn");
            if (db.Roles.Any(r => r.NameAr == arName && (!id.HasValue || r.Id != id.Value)))
                return ServiceResult.Fail(LanguageHelper.T("A role with this Arabic name already exists.", "يوجد دور بنفس الاسم العربي."), "NameAr");
            if (model.Selected.Count == 0)
                return ServiceResult.Fail(LanguageHelper.T("Choose at least one permission.", "اختر صلاحية واحدة على الأقل."));

            return null;
        }

        private static void Apply(Role role, RoleViewModel model)
        {
            role.NameEn = model.NameEn.Trim();
            role.NameAr = model.NameAr.Trim();
            role.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        }
    }
}
