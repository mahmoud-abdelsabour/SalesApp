using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using WebApplication2.Helpers;
using WebApplication2.Models.Data;
using WebApplication2.Models.Entities;
using WebApplication2.Models.ViewModels;
using WebApplication2.Security;
using WebApplication2.Services.Common;

namespace WebApplication2.Services
{
    /// <summary>What happened when a user was activated / deactivated.</summary>
    public class ToggleActiveOutcome
    {
        public bool IsActive { get; set; }

        /// <summary>True when the user deactivated their own account (the page then logs them out).</summary>
        public bool SignOut { get; set; }
    }

    /// <summary>
    /// User accounts. Role safety rules: nobody changes their own role; there is always at least one
    /// active administrator; and you can only manage users, or give roles, within your own permissions.
    /// </summary>
    public class UserService
    {
        private readonly AppDbContext db;
        private readonly SessionService sessions;

        private readonly UserAccess editor;

        public UserService(AppDbContext db, SessionService sessions, UserAccess editor)
        {
            this.db = db;
            this.sessions = sessions;
            this.editor = editor;
        }

        public List<UserViewModel> GetAll(string currentUsername)
        {
            bool ar = LanguageHelper.IsArabic();

            return db.Users.AsNoTracking()
                .Include(u => u.Role.Permissions)
                .OrderBy(u => u.Username)
                .ToList()
                .Select(u => ToModel(u, currentUsername, ar))
                .ToList();
        }

        /// <summary>The user for editing (inactive users can be edited too), or null.</summary>
        public UserViewModel Get(Guid id, string currentUsername)
        {
            var user = Load(id);
            if (user == null)
                return null;

            var model = ToModel(user, currentUsername, LanguageHelper.IsArabic());
            FillRoleOptions(model);
            return model;
        }

        /// <summary>The roles this editor may give, plus the one the user already has.</summary>
        public void FillRoleOptions(UserViewModel model)
        {
            bool ar = LanguageHelper.IsArabic();
            var stored = model.Id == Guid.Empty ? null : db.Users.AsNoTracking().Where(u => u.Id == model.Id).Select(u => new { u.RoleId, u.Username }).FirstOrDefault();
            Guid? current = stored == null ? (Guid?)null : stored.RoleId;

            model.IsSelf = stored != null && stored.Username == editor.Username;
            model.RoleOptions = db.Roles.AsNoTracking()
                .Include(r => r.Permissions)
                .OrderByDescending(r => r.IsSystem).ThenBy(r => r.CreatedOn).ThenBy(r => r.Id)
                .ToList()
                .Where(r => CanAssign(r) || r.Id == current)
                .Select(r => new SelectListItem { Value = r.Id.ToString(), Text = ar ? r.NameAr : r.NameEn })
                .ToList();

            // a disabled drop-down isn't posted back: keep showing the stored role
            if (!model.RoleId.HasValue)
                model.RoleId = current;
        }

        public ServiceResult Create(UserViewModel model)
        {
            if (UsernameExists(model.Username, null))
                return ServiceResult.Fail(Resources.Labels.UsernameDuplicate, "Username");

            var role = model.RoleId.HasValue ? LoadRole(model.RoleId.Value) : null;
            if (role == null)
                return ServiceResult.Fail(ChooseRoleError, "RoleId");
            if (!CanAssign(role))
                return ServiceResult.Fail(RoleBeyondYoursError, "RoleId");

            db.Users.Add(new User
            {
                Username = model.Username,
                FullName = model.FullName,
                Email = model.Email,
                PasswordEncrypted = PasswordHelper.Hash(model.Password),
                IsActive = true,
                RoleId = role.Id
            });
            db.SaveChanges();

            return ServiceResult.Ok();
        }

        /// <summary>
        /// Updates a user. The result value is true when the signed-in user renamed their own account,
        /// so the caller can reissue the login cookie (it stores the username).
        /// </summary>
        public ServiceResult<bool> Update(Guid id, UserViewModel model, string currentUsername)
        {
            var user = Load(id);
            if (user == null)
                return ServiceResult<bool>.NotFound();

            bool self = user.Username == currentUsername;
            if (!self && !CanAssign(user.Role))
                return ServiceResult<bool>.Fail(UserBeyondYoursError);

            if (UsernameExists(model.Username, id))
                return ServiceResult<bool>.Fail(Resources.Labels.UsernameDuplicate, "Username");

            if (model.RoleId.HasValue && model.RoleId.Value != user.RoleId)
            {
                if (self)
                    return ServiceResult<bool>.Fail(LanguageHelper.T("You can't change your own role.", "لا يمكنك تغيير دورك."), "RoleId");

                var role = LoadRole(model.RoleId.Value);
                if (role == null)
                    return ServiceResult<bool>.Fail(ChooseRoleError, "RoleId");
                if (!CanAssign(role))
                    return ServiceResult<bool>.Fail(RoleBeyondYoursError, "RoleId");
                if (IsLastActiveAdministrator(user) && !role.IsSystem)
                    return ServiceResult<bool>.Fail(LastAdministratorError, "RoleId");

                user.Role = role;
                user.RoleId = role.Id;
            }

            bool renamedSelf = self && user.Username != model.Username;

            user.Username = model.Username;
            user.FullName = model.FullName;
            user.Email = model.Email;
            db.SaveChanges();

            return ServiceResult<bool>.Ok(renamedSelf);
        }

        /// <summary>The reset-password form, only for the signed-in user's own account.</summary>
        public ServiceResult<ResetPasswordViewModel> GetResetPasswordForm(Guid id, string currentUsername)
        {
            var user = db.Users.FirstOrDefault(u => u.Id == id);
            if (user == null)
                return ServiceResult<ResetPasswordViewModel>.NotFound();

            if (user.Username != currentUsername)
                return ServiceResult<ResetPasswordViewModel>.Fail(OwnPasswordOnlyError);

            return ServiceResult<ResetPasswordViewModel>.Ok(new ResetPasswordViewModel
            {
                Id = user.Id,
                Username = user.Username
            });
        }

        public ServiceResult ResetPassword(Guid id, ResetPasswordViewModel model, string currentUsername)
        {
            var user = db.Users.FirstOrDefault(u => u.Id == id);
            if (user == null)
                return ServiceResult.NotFound();

            if (user.Username != currentUsername)
                return ServiceResult.Fail(OwnPasswordOnlyError);

            user.PasswordEncrypted = PasswordHelper.Hash(model.NewPassword);
            db.SaveChanges();

            return ServiceResult.Ok();
        }

        /// <summary>
        /// Activates or deactivates a user. The last active administrator can't be deactivated, and a
        /// deactivated user loses all sessions (the caller's own session too when they deactivate themselves).
        /// </summary>
        public ServiceResult<ToggleActiveOutcome> ToggleActive(Guid id, string currentUsername, string currentSessionToken)
        {
            var user = Load(id);
            if (user == null)
                return ServiceResult<ToggleActiveOutcome>.Fail(LanguageHelper.T("User not found.", "المستخدم غير موجود."));

            if (user.Username != currentUsername && !CanAssign(user.Role))
                return ServiceResult<ToggleActiveOutcome>.Fail(UserBeyondYoursError);

            if (IsLastActiveAdministrator(user))
                return ServiceResult<ToggleActiveOutcome>.Fail(LastAdministratorError);

            user.IsActive = !user.IsActive;

            // Deactivated users must be signed out everywhere (saved together with the status change)
            if (!user.IsActive)
                sessions.EndAllSessions(user.Id);

            db.SaveChanges();

            bool signOut = !user.IsActive && user.Username == currentUsername;
            if (signOut)
                sessions.EndSession(currentSessionToken);

            return ServiceResult<ToggleActiveOutcome>.Ok(
                new ToggleActiveOutcome { IsActive = user.IsActive, SignOut = signOut },
                user.IsActive ? Resources.Labels.SaveSuccess : Resources.Labels.UserDeactivated);
        }

        /// <summary>May the editor change this user's account? (Their role must be within the editor's own permissions.)</summary>
        public bool CanManage(Guid id, string currentUsername)
        {
            var user = Load(id);
            return user != null && (user.Username == currentUsername || CanAssign(user.Role));
        }

        // Only an administrator deals in administrators; others stay within the permissions they hold
        private bool CanAssign(Role role)
        {
            return editor.IsAdministrator || (!role.IsSystem && role.Permissions.All(p => editor.Has(p.Permission)));
        }

        private bool IsLastActiveAdministrator(User user)
        {
            return user.IsActive && user.Role.IsSystem && db.Users.Count(u => u.IsActive && u.Role.IsSystem) <= 1;
        }

        private User Load(Guid id)
        {
            return db.Users.Include(u => u.Role.Permissions).FirstOrDefault(u => u.Id == id);
        }

        private Role LoadRole(Guid id)
        {
            return db.Roles.Include(r => r.Permissions).FirstOrDefault(r => r.Id == id);
        }

        private UserViewModel ToModel(User user, string currentUsername, bool ar)
        {
            bool self = user.Username == currentUsername;
            return new UserViewModel
            {
                Id = user.Id,
                Username = user.Username,
                FullName = user.FullName,
                Email = user.Email,
                IsActive = user.IsActive,
                RoleId = user.RoleId,
                RoleName = ar ? user.Role.NameAr : user.Role.NameEn,
                IsAdministrator = user.Role.IsSystem,
                IsSelf = self,
                CanManage = self || CanAssign(user.Role)
            };
        }

        private static string OwnPasswordOnlyError
        {
            get { return LanguageHelper.T("You can only reset your own password.", "يمكنك تغيير كلمة مرورك فقط."); }
        }

        private static string ChooseRoleError
        {
            get { return LanguageHelper.T("Choose a role.", "اختر دوراً."); }
        }

        private static string RoleBeyondYoursError
        {
            get { return LanguageHelper.T("You can't give a role with more permissions than yours.", "لا يمكنك منح دور بصلاحيات أكثر من صلاحياتك."); }
        }

        private static string UserBeyondYoursError
        {
            get { return LanguageHelper.T("You can't manage a user with more permissions than yours.", "لا يمكنك إدارة مستخدم لديه صلاحيات أكثر من صلاحياتك."); }
        }

        private static string LastAdministratorError
        {
            get { return LanguageHelper.T("There must be at least one active administrator.", "يجب أن يبقى مدير نظام نشط واحد على الأقل."); }
        }

        private bool UsernameExists(string username, Guid? excludeId)
        {
            return db.Users.Any(u =>
                u.Username.ToLower() == username.ToLower() &&
                (!excludeId.HasValue || u.Id != excludeId.Value));
        }
    }
}
