using System.Text.Json.Serialization;
using JobMan;

namespace Jobman.UI.AspNetCore.Models;

public class JobListResponse
{
    public string Pool { get; set; }
    public int Total { get; set; }
    public int Skip { get; set; }
    public int Take { get; set; }
    public List<JobListRow> Items { get; set; }
}

public class JobListRow
{
    public long Id { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WorkItemStatus Status { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WorkItemType Type { get; set; }
    public string Pool { get; set; }
    public string ClassType { get; set; }
    public string MethodName { get; set; }
    public string Tag { get; set; }
    public DateTimeOffset NextExecuteTime { get; set; }
    public DateTimeOffset LastExecuteTime { get; set; }
    public int RetryCount { get; set; }
    public long ProcessTimeMs { get; set; }
    public string Description { get; set; }
    public bool CanCancel { get; set; }
    public bool CanRerun { get; set; }
}

public class JobDetailResponse : JobListRow
{
    public Guid Schedule { get; set; }
    public string Cron { get; set; }
    public string[] PropertyTypes { get; set; }
    public object[] ArgumentValues { get; set; }
}

public class JobCommandRequest
{
    public string Pool { get; set; }
    public long Id { get; set; }
}

public class JobCommandResponse
{
    public long Id { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WorkItemStatus Status { get; set; }
    public string Message { get; set; }
}
