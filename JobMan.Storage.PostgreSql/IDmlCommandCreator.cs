using Npgsql;
using System;

namespace JobMan.Storage.PostgreSql;

internal interface IPostgreDmlCommandCreator
{
    NpgsqlCommand CreateCommand();
    NpgsqlCommand CreateInsert(IWorkItemDefinition workItemDefinition);
    NpgsqlCommand CreateUpdateStatus(IWorkItemDefinition workItemDefinition);
    NpgsqlCommand CreateClean(WorkItemStatus status, DateTimeOffset maxTimeUtc);
    NpgsqlCommand CreatePeek(int recordCount, string poolName);
    NpgsqlCommand CreateMetrics();
    NpgsqlCommand CreateClaim(long id);
    NpgsqlCommand CreateRecoverInterrupted();
    NpgsqlCommand CreateRevertClaim(long id);
}
