using JobMan.Tests.Helpers;
using JobMan.Tests.Mock;

namespace JobMan.Tests.Unit;

#pragma warning disable xUnit1013
public class SerializerAndFactoryTests
{
    public SerializerAndFactoryTests()
    {
        TestGlobals.Reset();
    }

    public enum SampleKind
    {
        Low = 1,
        High = 2
    }

    public static void EnumJob(SampleKind kind)
    {
    }

    public static void GuidJob(Guid id, DateTimeOffset when)
    {
    }

    public static void ArrayJob(int[] values)
    {
    }

    public static void NullJob(string name)
    {
    }

    [Fact]
    public void Serializer_RoundTripsEnumGuidDateAndArray()
    {
        Guid id = Guid.NewGuid();
        DateTimeOffset when = new DateTimeOffset(2026, 12, 21, 8, 30, 0, TimeSpan.Zero);
        AssertRoundTrip(() => EnumJob(SampleKind.High), SampleKind.High);
        IWorkItemDefinition guidDefinition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => GuidJob(id, when));
        InvokeData guidData = RoundTrip(guidDefinition.Data);
        Assert.Equal(id, guidData.ArgumentValues[0]);
        Assert.Equal(when, Assert.IsType<DateTimeOffset>(guidData.ArgumentValues[1]));
        IWorkItemDefinition arrayDefinition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => ArrayJob(new int[] { 1, 2, 3 }));
        InvokeData arrayData = RoundTrip(arrayDefinition.Data);
        int[] values = Assert.IsType<int[]>(arrayData.ArgumentValues[0]);
        Assert.Equal(new int[] { 1, 2, 3 }, values);
    }

    [Fact]
    public void Serializer_RoundTripsNullArgument()
    {
        IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => NullJob(null));
        InvokeData data = RoundTrip(definition.Data);
        Assert.Null(data.ArgumentValues[0]);
    }

    [Fact]
    public void Serializer_RoundTripsInterfaceDto()
    {
        ITestDto1 dto = new TestDto1 { Name = "dto-name" };
        InvokeData original = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => SerializationTests.TestMethod2(dto)).Data;
        InvokeData restored = RoundTrip(original);
        Assert.Equal("dto-name", Assert.IsType<TestDto1>(restored.ArgumentValues[0]).Name);
    }

    [Fact]
    public void Serializer_InvalidJson_Throws()
    {
        Assert.ThrowsAny<Exception>(() => JobManGlobals.WorkServerOptions.WorkItemDefinitionSerializer.FromJson("{not-json"));
    }

    [Fact]
    public void TypeResolver_FindsKnownTypeAndMissesUnknown()
    {
        Type found = JobManGlobals.WorkServerOptions.TypeResolver.Get(typeof(SerializerAndFactoryTests).FullName);
        Assert.Equal(typeof(SerializerAndFactoryTests), found);
        Assert.Null(JobManGlobals.WorkServerOptions.TypeResolver.Get("JobMan.Tests.Unit.MissingType"));
    }

    [Fact]
    public void JobFactory_CreatesExecutableStaticJob()
    {
        InvokeData data = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => NullJob("x")).Data;
        IJob job = JobManGlobals.WorkServerOptions.JobFactory.Create(data);
        job.Execute();
        Assert.NotEqual(Guid.Empty, job.Id);
    }

    [Fact]
    public void JobFactory_UnknownType_Throws()
    {
        InvokeData data = new InvokeData("Missing.Type", "Run", Array.Empty<string>(), Array.Empty<object>());
        Assert.Throws<InvalidOperationException>(() => JobManGlobals.WorkServerOptions.JobFactory.Create(data));
    }

    [Fact]
    public void Clone_CopiesFieldsWithoutSharingMutationOfStatus()
    {
        IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => NullJob("clone"), tag: "t1");
        definition.Id = 42;
        definition.RetryCount = 3;
        IWorkItemDefinition clone = definition.Clone();
        clone.Status = WorkItemStatus.Fail;
        clone.RetryCount = 9;
        Assert.Equal(42, clone.Id);
        Assert.Equal("t1", clone.Tag);
        Assert.Equal(WorkItemStatus.WaitingProcess, definition.Status);
        Assert.Equal(3, definition.RetryCount);
    }

    static void AssertRoundTrip(System.Linq.Expressions.Expression<Action> expression, object expected)
    {
        InvokeData restored = RoundTrip(JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(expression).Data);
        Assert.Equal(expected, restored.ArgumentValues[0]);
    }

    static InvokeData RoundTrip(InvokeData data)
    {
        string json = JobManGlobals.WorkServerOptions.WorkItemDefinitionSerializer.ToJson(data);
        return JobManGlobals.WorkServerOptions.WorkItemDefinitionSerializer.FromJson(json);
    }
}
#pragma warning restore xUnit1013
