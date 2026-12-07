using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace WebApi.Infrastructure;

internal static class DatabaseConstraints
{
    public static bool IsForeignKeyViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteExtendedErrorCode: 787 }
            or PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };

    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 }
            or PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
