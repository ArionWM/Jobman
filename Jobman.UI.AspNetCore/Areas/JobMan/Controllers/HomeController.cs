using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using JobMan.TestHelpers;
using JobMan;
using Jobman.UI.AspNetCore.Models;

namespace Jobman.UI.AspNetCore.Areas.JobMan.Controllers;

[ApiExplorerSettings(IgnoreApi = true)]
[Area("JobMan")]
public class HomeController : Controller
{
    private readonly IWorkServer workServer;
    private readonly ILogger<HomeController> logger;

    public HomeController(IWorkServer workServer, ILogger<HomeController> logger)
    {
        this.workServer = workServer;
        this.logger = logger;
    }

    [HttpGet]
    public IActionResult Index()
    {
        return View();
    }

    [HttpPost]
    [HttpGet]
    public IActionResult AddLoadTest()
    {
        TestLoader testLoader = new TestLoader();
        Task.Run(() =>
        {
            testLoader.CreateLoad(10000, 2000);
        });

        return Ok();
    }

    [HttpPost]
    [Route("jobman/home/start")]
    public IActionResult Start()
    {
        if (this.workServer.Status == WorkServerStatus.Active || this.workServer.Status == WorkServerStatus.WaitingStop)
            return Conflict(new ServerCommandResponse { Status = this.workServer.Status });

        _ = Task.Run(async () =>
        {
            try
            {
                await this.workServer.StartAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                this.logger.LogError(ex, "WorkServer start failed");
            }
        });

        return Ok(new ServerCommandResponse { Status = this.workServer.Status });
    }

    [HttpPost]
    [Route("jobman/home/stop")]
    public IActionResult Stop()
    {
        if (this.workServer.Status == WorkServerStatus.Stopped || this.workServer.Status == WorkServerStatus.Terminated || this.workServer.Status == WorkServerStatus.WaitingStop)
            return Conflict(new ServerCommandResponse { Status = this.workServer.Status });

        _ = Task.Run(async () =>
        {
            try
            {
                await this.workServer.StopAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                this.logger.LogError(ex, "WorkServer stop failed");
            }
        });

        return Ok(new ServerCommandResponse { Status = this.workServer.Status });
    }
}
