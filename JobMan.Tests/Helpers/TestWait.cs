namespace JobMan.Tests.Helpers;

internal static class TestWait
{
    public static void Until(Func<bool> condition, int timeoutMs = 5000, int pollMs = 25)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return;
            Thread.Sleep(pollMs);
        }
        Assert.True(condition(), "Condition was not met before the timeout.");
    }

    public static async Task UntilAsync(Func<bool> condition, int timeoutMs = 5000, int pollMs = 25)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return;
            await Task.Delay(pollMs);
        }
        Assert.True(condition(), "Condition was not met before the timeout.");
    }
}
