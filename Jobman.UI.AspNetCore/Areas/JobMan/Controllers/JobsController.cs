using JobMan;
using Jobman.UI.AspNetCore.Models;
using Microsoft.AspNetCore.Mvc;

namespace Jobman.UI.AspNetCore.Areas.JobMan.Controllers;

[ApiExplorerSettings(IgnoreApi = true)]
[Area("JobMan")]
public class JobsController : Controller
{
    const int DefaultTake = 50;
    const int MaxTake = 200;
    readonly IWorkServer workServer;

    public JobsController(IWorkServer workServer)
    {
        this.workServer = workServer;
    }

    [HttpGet]
    [Route("jobman/jobs")]
    public IActionResult Index(string pool)
    {
        if (!string.IsNullOrWhiteSpace(pool) && this.FindUiPool(pool) == null)
            return NotFound();
        return View();
    }

    [HttpGet]
    [Route("jobman/jobs/list")]
    public IActionResult List(string pool, string status, int skip = 0, int take = DefaultTake)
    {
        IWorkPool workPool = this.FindUiPool(pool);
        if (workPool == null)
            return NotFound();
        if (!this.TryParseStatus(status, out WorkItemStatus? statusValue))
            return BadRequest();
        if (skip < 0)
            skip = 0;
        if (take <= 0)
            take = DefaultTake;
        if (take > MaxTake)
            take = MaxTake;

        IWorkItemStorage storage = workPool.Options.Storage;
        IWorkItemDefinition[] items = storage.List(workPool.Name, statusValue, skip, take);
        JobListResponse response = new JobListResponse
        {
            Pool = workPool.Name,
            Total = storage.Count(workPool.Name, statusValue),
            Skip = skip,
            Take = take,
            Items = new List<JobListRow>()
        };
        foreach (IWorkItemDefinition item in items)
            response.Items.Add(this.ToListRow(item));
        return Json(response);
    }

    [HttpGet]
    [Route("jobman/jobs/detail")]
    public IActionResult Detail(string pool, long id)
    {
        IWorkPool workPool = this.FindUiPool(pool);
        if (workPool == null)
            return NotFound();
        IWorkItemDefinition item = workPool.Options.Storage.Get(id);
        if (item == null || item.Pool != workPool.Name)
            return NotFound();
        return Json(this.ToDetail(item));
    }

    [HttpPost]
    [Route("jobman/jobs/cancel")]
    public IActionResult Cancel([FromBody] JobCommandRequest request)
    {
        return this.RunCommand(request, cancel: true);
    }

    [HttpPost]
    [Route("jobman/jobs/rerun")]
    public IActionResult Rerun([FromBody] JobCommandRequest request)
    {
        return this.RunCommand(request, cancel: false);
    }

    IActionResult RunCommand(JobCommandRequest request, bool cancel)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Pool) || request.Id <= 0)
            return BadRequest();
        IWorkPool workPool = this.FindUiPool(request.Pool);
        if (workPool == null)
            return NotFound();
        IWorkItemStorage storage = workPool.Options.Storage;
        IWorkItemDefinition item = storage.Get(request.Id);
        if (item == null || item.Pool != workPool.Name)
            return NotFound();

        bool changed = cancel ? storage.TryCancelWaiting(request.Id) : storage.TryRequeue(request.Id);
        IWorkItemDefinition current = storage.Get(request.Id) ?? item;
        JobCommandResponse response = new JobCommandResponse
        {
            Id = current.Id,
            Status = current.Status,
            Message = changed ? null : (cancel ? "Job is not waiting." : "Job cannot be requeued.")
        };
        if (!changed)
            return Conflict(response);
        return Ok(response);
    }

    IWorkPool FindUiPool(string poolName)
    {
        if (string.IsNullOrWhiteSpace(poolName))
            return null;
        foreach (IWorkPool pool in this.workServer.Pools)
        {
            if (pool.Name == poolName && pool.Options.ShowInUi)
                return pool;
        }
        return null;
    }

    bool TryParseStatus(string status, out WorkItemStatus? statusValue)
    {
        statusValue = null;
        if (string.IsNullOrWhiteSpace(status))
            return true;
        if (Enum.TryParse(status, true, out WorkItemStatus parsed))
        {
            statusValue = parsed;
            return true;
        }
        return false;
    }

    JobListRow ToListRow(IWorkItemDefinition item)
    {
        JobListRow row = new JobListRow();
        this.FillRow(row, item);
        return row;
    }

    JobDetailResponse ToDetail(IWorkItemDefinition item)
    {
        JobDetailResponse detail = new JobDetailResponse();
        this.FillRow(detail, item);
        detail.Schedule = item.Schedule;
        detail.Cron = item.Cron;
        detail.PropertyTypes = item.Data?.PropertyTypes;
        detail.ArgumentValues = item.Data?.ArgumentValues;
        return detail;
    }

    void FillRow(JobListRow row, IWorkItemDefinition item)
    {
        row.Id = item.Id;
        row.Status = item.Status;
        row.Type = item.Type;
        row.Pool = item.Pool;
        row.ClassType = item.Data?.ClassType;
        row.MethodName = item.Data?.MethodName;
        row.Tag = item.Tag;
        row.NextExecuteTime = item.NextExecuteTime;
        row.LastExecuteTime = item.LastExecuteTime;
        row.RetryCount = item.RetryCount;
        row.ProcessTimeMs = item.ProcessTimeMs;
        row.Description = item.Description;
        row.CanCancel = item.Status == WorkItemStatus.WaitingProcess;
        row.CanRerun = item.Status == WorkItemStatus.Completed || item.Status == WorkItemStatus.Fail || item.Status == WorkItemStatus.Canceled;
    }
}
