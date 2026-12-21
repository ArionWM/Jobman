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
}
