using JobMan.Factories;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobMan.Tests.Helpers;

internal static class TestGlobals
{
    public static void Reset()
    {
        JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;
        JobManGlobals.Time = new DefaultTimeResolver();
        JobManGlobals.WorkServerOptions = new WorkServerOptions();
    }
}
