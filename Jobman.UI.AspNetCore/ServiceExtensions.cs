using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Jobman.UI.AspNetCore;

public static class ServiceExtensions
{
    public static void UseJobManUi(this WebApplication app)
    {
        app.UseStaticFiles();

        app.MapControllerRoute(
            name: "JobmanRoot",
            pattern: "jobman",
            defaults: new { area = "JobMan", controller = "Home", action = "Index" });

        app.MapControllerRoute(
            name: "JobmanJobs",
            pattern: "jobman/jobs",
            defaults: new { area = "JobMan", controller = "Jobs", action = "Index" });

        app.MapControllerRoute(
            name: "Areas",
            pattern: "{area:exists}/{controller=Home}/{action=Index}");
    }
}
