using AccountSystem.Application.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AccountSystem.Infrastructure.Persistence;

internal class TransferConflictDetector : ITransferConflictDetector
{
    private const string IdempotencyIndex = "'UX_Transfers_CreatedById_IdempotencyKey'";

    public bool IsConflict(Exception exception)
    {
        if (exception is DbUpdateConcurrencyException)
            return true;

        // SQL Server identifica el índice único en el mensaje del error 2601.
        return exception is DbUpdateException { InnerException: SqlException sql } &&
            sql.Errors.Cast<SqlError>().Any(error => error.Number == 2601 &&
                error.Message.Contains(IdempotencyIndex, StringComparison.Ordinal));
    }
}
