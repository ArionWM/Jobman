using JobMan;
using Jobman.UI.AspNetCore.Models;
using Microsoft.AspNetCore.Mvc;

namespace Jobman.UI.AspNetCore.Areas.JobMan.Controllers;

[ApiExplorerSettings(IgnoreApi = true)]
[Area("JobMan")]
[ApiController]
public class MetricsController : ControllerBase
{
    private readonly IWorkServer workServer;

    public MetricsController(IWorkServer workServer)
    {
        this.workServer = workServer;
    }

    [Route("jobman/metrics/server")]
    [HttpGet]
    public WorkServerMetrics Server()
    {
        WorkServerMetrics metrics = this.workServer.Metrics;
        return metrics;
    }

    [Route("jobman/metrics/dashboard")]
    [HttpGet]
    public DashboardResponse Dashboard()
    {
        WorkServerMetrics metrics = this.workServer.Metrics;
        DashboardResponse response = new DashboardResponse
        {
            Name = this.workServer.Name,
            Status = this.workServer.Status,
            PoolCount = metrics.PoolCount,
            WorkerCount = metrics.WorkerCount,
            WorkDataGlobal = metrics.WorkDataGlobal,
            WorkDataPoolsUi = metrics.WorkDataPoolsUi,
            Pools = new List<DashboardPoolRow>()
        };

        foreach (IWorkPool pool in this.workServer.Pools)
        {
            if (!pool.Options.ShowInUi)
                continue;

            ProcessDataSample sample = pool.Metrics.GetLast();
            IWorkItemStorage storage = pool.Options.Storage;
            DashboardPoolRow row = new DashboardPoolRow
            {
                Name = pool.Name,
                Status = pool.Status,
                WorkerCount = pool.EnabledWorkerCount,
                Waiting = storage == null ? 0 : storage.Count(pool.Name, WorkItemStatus.WaitingProcess),
                InQueue = pool.PreProcessBufferCount,
                Processed = sample?.Processed ?? 0,
                Fail = sample?.Fail ?? 0,
                LastError = pool.LastError?.Message
            };
            response.Pools.Add(row);
        }

        return response;
    }
}
