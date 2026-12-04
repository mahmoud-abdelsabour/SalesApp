using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using WebApplication2.Helpers;
using WebApplication2.Models.Common;

namespace WebApplication2.Models.Data
{
    /// <summary>
    /// Fills the BaseModel fields just before changes are saved, and turns every delete into a
    /// soft delete, so no code path can remove a row.
    /// </summary>
    public static class ModelStamper
    {
        public static void Apply(DbChangeTracker tracker, Guid userId)
        {
            var now = AppTime.UtcNow;

            tracker.DetectChanges();

            foreach (var entry in tracker.Entries<BaseModel>().ToList())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        Created(entry.Entity, userId, now);
                        break;

                    case EntityState.Deleted:
                        // keep the row: only the delete flag and its stamp are written
                        entry.State = EntityState.Unchanged;
                        entry.Property(e => e.IsDeleted).CurrentValue = true;
                        entry.Property(e => e.DeletedOn).CurrentValue = now;
                        entry.Property(e => e.DeletedBy).CurrentValue = userId;
                        break;

                    case EntityState.Modified:
                        Modified(entry, userId, now);
                        break;
                }
            }
        }

        private static void Created(BaseModel model, Guid userId, DateTime now)
        {
            if (model.Id == Guid.Empty)
                model.Id = SequentialGuid.NewGuid();

            model.CreatedOn = now;
            model.CreatedBy = userId;
            model.ModifiedOn = null;
            model.ModifiedBy = null;
            model.DeletedOn = null;
            model.DeletedBy = null;
            model.IsDeleted = false;
        }

        private static void Modified(DbEntityEntry<BaseModel> entry, Guid userId, DateTime now)
        {
            // who created a row never changes
            entry.Property(e => e.CreatedOn).IsModified = false;
            entry.Property(e => e.CreatedBy).IsModified = false;

            entry.Property(e => e.ModifiedOn).CurrentValue = now;
            entry.Property(e => e.ModifiedBy).CurrentValue = userId;

            var deleted = entry.Property(e => e.IsDeleted);
            if (!deleted.IsModified || Equals(deleted.OriginalValue, deleted.CurrentValue))
                return;

            // soft deleted by setting the flag, or restored by clearing it
            bool isDeleted = deleted.CurrentValue;
            entry.Property(e => e.DeletedOn).CurrentValue = isDeleted ? now : (DateTime?)null;
            entry.Property(e => e.DeletedBy).CurrentValue = isDeleted ? userId : (Guid?)null;
        }
    }
}
