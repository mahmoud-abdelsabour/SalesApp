using System;
using Microsoft.Data.SqlClient;

namespace Dukkan.Services.Common
{
    public static class DatabaseErrors
    {
        /// <summary>A save refused by a unique index: somebody else saved the same value a moment ago.</summary>
        public static bool IsDuplicateKey(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                var sql = e as SqlException;
                if (sql != null && (sql.Number == 2601 || sql.Number == 2627))
                    return true;
            }
            return false;
        }
    }
}
