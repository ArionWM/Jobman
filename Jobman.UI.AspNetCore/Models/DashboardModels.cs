using System.Text.Json.Serialization;
using JobMan;

namespace Jobman.UI.AspNetCore.Models;

public class DashboardResponse
{
    public string Name { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WorkServerStatus Status { get; set; }
    public int PoolCount { get; set; }
    public int WorkerCount { get; set; }
    public ProcessDataSample WorkDataGlobal { get; set; }
    public Dictionary<string, ProcessDataSample> WorkDataPoolsUi { get; set; }
    public List<DashboardPoolRow> Pools { get; set; }
}

public class DashboardPoolRow
{
    public string Name { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WorkPoolStatus Status { get; set; }
    public int WorkerCount { get; set; }
    public int Waiting { get; set; }
    public int InQueue { get; set; }
    public int Processed { get; set; }
    public int Fail { get; set; }
    public string LastError { get; set; }
}

public class ServerCommandResponse
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WorkServerStatus Status { get; set; }
}
