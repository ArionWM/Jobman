using JobMan.Tests.Helpers;
using System.Linq.Expressions;
using System.Reflection;

namespace JobMan.Tests.Unit;

#pragma warning disable xUnit1013
public class WorkItemDefinitionFactoryTests
{
    public WorkItemDefinitionFactoryTests()
    {
        TestGlobals.Reset();
    }

    public static void PublicStaticJob()
    {
    }

    public static void PublicStaticJobWithArgs(string name, int? count)
    {
    }

    [JobMan("Mailing")]
    public static void AttributedPoolJob()
    {
    }

    public static void GenericJob<T>(T value)
    {
    }

    public static void ByRefJob(ref int value)
    {
    }

    public static void OutJob(out int value)
    {
        value = 1;
    }

    static void PrivateStaticJob()
    {
    }

    public void InstanceJob()
    {
    }

    void PrivateInstanceJob()
    {
    }

    [Fact]
    public void Create_SetsWaitingSingleRunAndDefaultPool()
    {
        IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PublicStaticJob());
        Assert.Equal(WorkItemStatus.WaitingProcess, definition.Status);
        Assert.Equal(WorkItemType.SingleRun, definition.Type);
        Assert.Equal(WorkPoolOptions.POOL_DEFAULT, definition.Pool);
        Assert.Equal(nameof(PublicStaticJob), definition.Data.MethodName);
    }

    [Fact]
    public void Create_WithDelay_SetsFutureNextExecuteTime()
    {
        DateTimeOffset before = JobManGlobals.Time.Now;
        IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PublicStaticJob(), TimeSpan.FromMinutes(5), tag: "delay-tag");
        Assert.True(definition.NextExecuteTime >= before.AddMinutes(5).AddSeconds(-1));
        Assert.Equal("delay-tag", definition.Tag);
    }

    [Fact]
    public void Create_WithCron_SetsRecurrentRun()
    {
        IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PublicStaticJob(), cronExpression: "0 1 * * *", poolName: "Mailing");
        Assert.Equal(WorkItemType.RecurrentRun, definition.Type);
        Assert.Equal("0 1 * * *", definition.Cron);
        Assert.Equal("Mailing", definition.Pool);
        Assert.True(definition.NextExecuteTime > JobManGlobals.Time.Now);
    }

    [Fact]
    public void Create_AppliesJobManAttributePool()
    {
        IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => AttributedPoolJob(), poolName: "Other");
        Assert.Equal("Mailing", definition.Pool);
    }

    [Fact]
    public void Create_CapturesNullableAndConstantArguments()
    {
        IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PublicStaticJobWithArgs("abc", 7));
        Assert.Equal("abc", definition.Data.ArgumentValues[0]);
        Assert.Equal(7, definition.Data.ArgumentValues[1]);
        Assert.Equal(typeof(int?).FullName, definition.Data.PropertyTypes[1]);
    }

    [Fact]
    public void Create_RejectsPrivateInstanceMethods()
    {
        Assert.Throws<NotSupportedException>(() => JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PrivateInstanceJob()));
    }

    [Fact]
    public void Create_PublicInstanceMethod_IsAcceptedByCurrentFactory()
    {
        IWorkItemDefinition publicInstance = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => InstanceJob());
        Assert.Equal(nameof(InstanceJob), publicInstance.Data.MethodName);
    }

    [Fact]
    public void Create_RejectsPrivateMethods()
    {
        Assert.Throws<NotSupportedException>(() => JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PrivateStaticJob()));
    }

    [Fact]
    public void Create_RejectsInvalidCron()
    {
        Assert.ThrowsAny<Exception>(() => JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PublicStaticJob(), cronExpression: "not-a-cron"));
    }

    [Fact]
    public void Validate_RequiresPoolCronAndInvokeData()
    {
        IWorkItemDefinitionFactory factory = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory;
        IWorkItemDefinition missingPool = factory.Create();
        missingPool.Type = WorkItemType.SingleRun;
        missingPool.NextExecuteTime = JobManGlobals.Time.Now;
        missingPool.Data = new InvokeData("Type", "Method", Array.Empty<string>(), Array.Empty<object>());
        Assert.Throws<InvalidDataException>(() => factory.Validate(missingPool));

        IWorkItemDefinition missingCron = factory.Create(() => PublicStaticJob());
        missingCron.Type = WorkItemType.RecurrentRun;
        missingCron.Cron = null;
        Assert.Throws<InvalidDataException>(() => factory.Validate(missingCron));

        IWorkItemDefinition missingData = factory.Create(() => PublicStaticJob());
        missingData.Data = null;
        Assert.Throws<InvalidDataException>(() => factory.Validate(missingData));
    }

    [Fact]
    public void Validate_RejectsByRefAndOutParameters()
    {
        ExposedFactory factory = new ExposedFactory();
        MethodInfo byRef = typeof(WorkItemDefinitionFactoryTests).GetMethod(nameof(ByRefJob));
        MethodInfo outMethod = typeof(WorkItemDefinitionFactoryTests).GetMethod(nameof(OutJob));
        Assert.Throws<NotSupportedException>(() => factory.ValidateParameter(byRef.GetParameters()[0]));
        Assert.Throws<NotSupportedException>(() => factory.ValidateParameter(outMethod.GetParameters()[0]));
    }

    [Fact]
    public void Validate_RejectsOpenGenericMethod()
    {
        ExposedFactory factory = new ExposedFactory();
        MethodInfo generic = typeof(WorkItemDefinitionFactoryTests).GetMethod(nameof(GenericJob));
        Assert.Throws<NotSupportedException>(() => factory.ValidateMethod(generic));
    }

    [Fact]
    public void Create_ClosedGenericMethod_RecordsCurrentFactoryBehavior()
    {
        Expression<Action> expression = () => GenericJob(3);
        Exception error = Record.Exception(() => JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(expression));
        if (error == null)
        {
            IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(expression);
            Assert.Equal("GenericJob", definition.Data.MethodName);
            Assert.Equal(3, definition.Data.ArgumentValues[0]);
        }
        else
        {
            Assert.IsType<NotSupportedException>(error);
        }
    }

    class ExposedFactory : DefaultWorkItemDefinitionFactory
    {
        public void ValidateParameter(ParameterInfo parameterInfo)
        {
            this.ValidateParameterType(parameterInfo);
        }

        public void ValidateMethod(MethodInfo methodInfo)
        {
            this.ValidateMethodInfo(methodInfo);
        }
    }
}
#pragma warning restore xUnit1013
