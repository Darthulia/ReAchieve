using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// Refuses any SQL UPDATE whose SET clause assigns a <c>ProfileId</c> column, before it is sent. <c>SaveChanges</c>
/// never writes <c>ProfileId</c> in an UPDATE, so this only stops bulk <c>ExecuteUpdate</c> (or other SQL) from
/// moving rows to another profile. Quoting styles of SQLite and SQL Server are both recognised.
/// </summary>
internal sealed partial class ProfileIdUpdateGuard : DbCommandInterceptor
{
    public static readonly ProfileIdUpdateGuard Instance = new();

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Check(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Check(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Check(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Check(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Check(command);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Check(command);
        return ValueTask.FromResult(result);
    }

    internal static bool SetsProfileId(string sql)
    {
        foreach (Match update in UpdateSetClause().Matches(sql))
        {
            if (ProfileIdAssignment().IsMatch(update.Groups["set"].Value))
            {
                return true;
            }
        }

        return false;
    }

    private static void Check(DbCommand command)
    {
        if (SetsProfileId(command.CommandText))
        {
            throw new ProfileIsolationException("An UPDATE may not change ProfileId; rows cannot move to another profile.");
        }
    }

    // The SET clause of each UPDATE statement, up to its WHERE / FROM / RETURNING / OUTPUT or the statement end.
    [GeneratedRegex(@"\bUPDATE\b[^;]*?\bSET\b(?<set>[^;]*?)(?=\bWHERE\b|\bFROM\b|\bRETURNING\b|\bOUTPUT\b|;|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex UpdateSetClause();

    // An assignment to a ProfileId column, optionally qualified and quoted ("ProfileId", [ProfileId], `ProfileId`).
    [GeneratedRegex(@"(?<![\w])[""\[`]?ProfileId[""\]`]?\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex ProfileIdAssignment();
}
