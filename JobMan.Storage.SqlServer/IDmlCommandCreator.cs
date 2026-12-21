using Microsoft.Data.SqlClient;
using System;

namespace JobMan.Storage.SqlServer;

internal interface IDmlCommandCreator
{
    SqlCommand CreateCommand();
    SqlCommand CreateInsert(IWorkItemDefinition workItemDefinition);
    SqlCommand CreateUpdateStatus(IWorkItemDefinition workItemDefinition);
    SqlCommand CreateClean(WorkItemStatus status, DateTimeOffset maxTimeUtc);
    SqlCommand CreatePeek(int recordCount, string poolName);
    SqlCommand CreateMetrics();
    SqlCommand CreateClaim(long id);
    SqlCommand CreateRecoverInterrupted();
    SqlCommand CreateRevertClaim(long id);
    SqlCommand CreateList(string poolName, WorkItemStatus? status, int skip, int take);
    SqlCommand CreateCount(string poolName, WorkItemStatus? status);
    SqlCommand CreateGet(long id);
    SqlCommand CreateCancelWaiting(long id, DateTimeOffset now);
    SqlCommand CreateRequeue(long id, DateTimeOffset now);
}
