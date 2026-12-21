using JobMan.Storage.MemoryStorage;
using JobMan.Tests.Helpers;
using Jobman.UI.AspNetCore.Areas.JobMan.Controllers;
using Jobman.UI.AspNetCore.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobMan.Tests.Ui;

public class DashboardControllerTests
{
    public DashboardControllerTests()
    {
        TestGlobals.Reset();
    }

    [Fact]
    public void Jobs_List_UnknownOrHiddenPool_ReturnsNotFound()
    {
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.AddPool("Hidden", pool =>
            {
                pool.ShowInUi = false;
                pool.ThreadCount = 1;
            });
            opt.UseInMemoryStorage();
        });
        JobsController controller = new JobsController(host.Server);
        Assert.IsType<NotFoundResult>(controller.List("Missing", null));
        Assert.IsType<NotFoundResult>(controller.List("Hidden", null));
        Assert.IsType<NotFoundResult>(controller.Index("Hidden"));
    }

    [Fact]
    public void Jobs_List_InvalidStatus_ReturnsBadRequest()
    {
        using TestServerHost host = TestServerHost.Create();
        JobsController controller = new JobsController(host.Server);
        Assert.IsType<BadRequestResult>(controller.List(WorkPoolOptions.POOL_DEFAULT, "not-a-status"));
    }

    [Fact]
    public void Jobs_ListAndDetail_ReturnStoredJob()
    {
        using TestServerHost host = TestServerHost.Create();
        JobManGlobals.WorkServerOptions = host.Server.Options;
        IWorkItemDefinition item = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => StorageTestJobs.SampleJobWithArgs("n", 2), tag: "ui");
        host.Storage.Set(item);
        JobsController controller = new JobsController(host.Server);
        JsonResult listResult = Assert.IsType<JsonResult>(controller.List(WorkPoolOptions.POOL_DEFAULT, "WaitingProcess", 0, 10));
        JobListResponse list = Assert.IsType<JobListResponse>(listResult.Value);
        Assert.Equal(1, list.Total);
        Assert.Equal(item.Id, list.Items.Single().Id);
        Assert.True(list.Items.Single().CanCancel);

        JsonResult detailResult = Assert.IsType<JsonResult>(controller.Detail(WorkPoolOptions.POOL_DEFAULT, item.Id));
        JobDetailResponse detail = Assert.IsType<JobDetailResponse>(detailResult.Value);
        Assert.Equal("ui", detail.Tag);
        Assert.Equal(nameof(StorageTestJobs.SampleJobWithArgs), detail.MethodName);
        Assert.IsType<NotFoundResult>(controller.Detail("Missing", item.Id));
    }

    [Fact]
    public void Jobs_CancelAndRerun_ReturnConflictWhenStateDoesNotAllow()
    {
        using TestServerHost host = TestServerHost.Create();
        JobManGlobals.WorkServerOptions = host.Server.Options;
        IWorkItemDefinition item = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => StorageTestJobs.SampleJob());
        host.Storage.Set(item);
        Assert.Equal(WorkItemStatus.WaitingProcess, host.Storage.Get(item.Id).Status);
        JobsController controller = new JobsController(host.Server);
        Assert.IsType<BadRequestResult>(controller.Cancel(null));
        OkObjectResult cancelOk = Assert.IsType<OkObjectResult>(controller.Cancel(new JobCommandRequest { Pool = WorkPoolOptions.POOL_DEFAULT, Id = item.Id }));
        Assert.Equal(WorkItemStatus.Canceled, Assert.IsType<JobCommandResponse>(cancelOk.Value).Status);
        Assert.IsType<ConflictObjectResult>(controller.Cancel(new JobCommandRequest { Pool = WorkPoolOptions.POOL_DEFAULT, Id = item.Id }));

        OkObjectResult rerunOk = Assert.IsType<OkObjectResult>(controller.Rerun(new JobCommandRequest { Pool = WorkPoolOptions.POOL_DEFAULT, Id = item.Id }));
        Assert.Equal(WorkItemStatus.WaitingProcess, Assert.IsType<JobCommandResponse>(rerunOk.Value).Status);
        Assert.IsType<ConflictObjectResult>(controller.Rerun(new JobCommandRequest { Pool = WorkPoolOptions.POOL_DEFAULT, Id = item.Id }));
        Assert.IsType<NotFoundResult>(controller.Cancel(new JobCommandRequest { Pool = WorkPoolOptions.POOL_DEFAULT, Id = 999999 }));
    }

    [Fact]
    public async Task Home_StartAndStop_ReturnConflictForInvalidState()
    {
        using TestServerHost host = TestServerHost.Create();
        HomeController controller = new HomeController(host.Server, NullLogger<HomeController>.Instance);
        Assert.IsType<ConflictObjectResult>(controller.Stop());
        await host.Server.StartAsync(CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(controller.Start());
        OkObjectResult stop = Assert.IsType<OkObjectResult>(controller.Stop());
        Assert.IsType<ServerCommandResponse>(stop.Value);
        TestWait.Until(() => host.Server.Status == WorkServerStatus.Stopped);
    }

    [Fact]
    public void Metrics_Dashboard_OmitsHiddenPools()
    {
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.AddPool("Hidden", pool =>
            {
                pool.ShowInUi = false;
                pool.ThreadCount = 1;
            });
            opt.UseInMemoryStorage();
        });
        MetricsController controller = new MetricsController(host.Server);
        DashboardResponse dashboard = controller.Dashboard();
        Assert.Contains(dashboard.Pools, pool => pool.Name == WorkPoolOptions.POOL_DEFAULT);
        Assert.DoesNotContain(dashboard.Pools, pool => pool.Name == "Hidden");
        Assert.Equal(host.Server.Name, controller.Server().Name);
    }
}
