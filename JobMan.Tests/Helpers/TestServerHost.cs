using JobMan.Factories;
using JobMan.Storage.MemoryStorage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobMan.Tests.Helpers;

internal sealed class TestServerHost : IDisposable
{
    public ServiceProvider Provider { get; }
    public WorkServer Server { get; }
    public InMemoryStorage Storage { get; }

    TestServerHost(ServiceProvider provider, WorkServer server, InMemoryStorage storage)
    {
        this.Provider = provider;
        this.Server = server;
        this.Storage = storage;
    }

    public static TestServerHost Create(Action<IWorkServerOptions> configure = null)
    {
        StopPreviousServer();
        TestGlobals.Reset();
        ServiceCollection services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory, NullLoggerFactory>();
        services.AddJobMan(opt =>
        {
            opt.DelayedStart = false;
            opt.CleanJobsScheduleCron = null;
            opt.UseInMemoryStorage();
            configure?.Invoke(opt);
        });
        ServiceProvider provider = services.BuildServiceProvider();
        WorkServer server = provider.GetRequiredService<IWorkServer>() as WorkServer;
        JobManGlobals.Time = new DefaultTimeResolver();
        InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;
        storage?.ClearAll();
        return new TestServerHost(provider, server, storage);
    }

    public void Dispose()
    {
        try
        {
            if (this.Server.Status == WorkServerStatus.Active || this.Server.Status == WorkServerStatus.WaitingStop)
                this.Server.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (InvalidOperationException)
        {
        }
        this.Provider.Dispose();
        TestGlobals.Reset();
    }

    static void StopPreviousServer()
    {
        if (JobManGlobals.Server is WorkServer previous && (previous.Status == WorkServerStatus.Active || previous.Status == WorkServerStatus.WaitingStop))
        {
            try
            {
                previous.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (InvalidOperationException)
            {
            }
        }
    }
}
