using JobMan.Storage.PostgreSql;
using JobMan.Storage.SqlServer;
using JobMan.Tests.Helpers;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace JobMan.Tests.Storage;

public class DmlCommandCreatorTests
{
    public DmlCommandCreatorTests()
    {
        TestGlobals.Reset();
    }

    [Fact]
    public void SqlServer_PeekClaimRecoverAndRequeue_UseExpectedStatusCodes()
    {
        using SqlConnection connection = new SqlConnection(@"Server=.;Database=unused;");
        DmlCommandCreator creator = new DmlCommandCreator(connection);
        using SqlCommand peek = creator.CreatePeek(3, "Mailing");
        Assert.Contains("Status] = 10", peek.CommandText);
        Assert.Contains("status] = 14", peek.CommandText);
        Assert.Equal(3, peek.Parameters["@tcount"].Value);
        Assert.Equal("Mailing", peek.Parameters["@pool"].Value);

        using SqlCommand claim = creator.CreateClaim(9);
        Assert.Contains("[Status] = 16", claim.CommandText);
        using SqlCommand recover = creator.CreateRecoverInterrupted();
        Assert.Contains("14, 16, 20", recover.CommandText);
        using SqlCommand cancel = creator.CreateCancelWaiting(9, DateTimeOffset.UtcNow);
        Assert.Contains("[Status] = 99", cancel.CommandText);
        using SqlCommand requeue = creator.CreateRequeue(9, DateTimeOffset.UtcNow);
        Assert.Contains("[Status] in (50, 99, 100)", requeue.CommandText);
        using SqlCommand list = creator.CreateList("Mailing", WorkItemStatus.Fail, 5, 25);
        Assert.Contains("offset @skip rows fetch next @take rows only", list.CommandText);
        Assert.Equal((int)WorkItemStatus.Fail, list.Parameters["@status"].Value);
    }

    [Fact]
    public void PostgreSql_PeekClaimRecoverAndRequeue_UseExpectedStatusCodes()
    {
        using NpgsqlConnection connection = new NpgsqlConnection("Host=localhost;Database=unused;Username=unused");
        PostgreDmlCommandCreator creator = new PostgreDmlCommandCreator(connection);
        using NpgsqlCommand peek = creator.CreatePeek(3, "Mailing");
        Assert.Contains("Status = 10", peek.CommandText);
        Assert.Contains("status = 14", peek.CommandText);
        Assert.Equal(3, peek.Parameters["@tcount"].Value);
        Assert.Equal("Mailing", peek.Parameters["@pool"].Value);

        using NpgsqlCommand claim = creator.CreateClaim(9);
        Assert.Contains("Status = 16", claim.CommandText);
        using NpgsqlCommand recover = creator.CreateRecoverInterrupted();
        Assert.Contains("14, 16, 20", recover.CommandText);
        using NpgsqlCommand cancel = creator.CreateCancelWaiting(9, DateTimeOffset.UtcNow);
        Assert.Contains("Status = 99", cancel.CommandText);
        using NpgsqlCommand requeue = creator.CreateRequeue(9, DateTimeOffset.UtcNow);
        Assert.Contains("Status in (50, 99, 100)", requeue.CommandText);
        using NpgsqlCommand list = creator.CreateList("Mailing", WorkItemStatus.Fail, 5, 25);
        Assert.Contains("limit @take offset @skip", list.CommandText);
        Assert.Equal((int)WorkItemStatus.Fail, list.Parameters["@status"].Value);
    }
}
