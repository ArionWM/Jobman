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
    NpgsqlCommand CreateList(string poolName, WorkItemStatus? status, int skip, int take);
    NpgsqlCommand CreateCount(string poolName, WorkItemStatus? status);
    NpgsqlCommand CreateGet(long id);
    NpgsqlCommand CreateCancelWaiting(long id, DateTimeOffset now);
    NpgsqlCommand CreateRequeue(long id, DateTimeOffset now);
}
