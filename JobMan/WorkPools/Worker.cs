using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using ThreadState = System.Threading.ThreadState;

namespace JobMan
{
    public class Worker : IWorker
    {
        protected ILogger logger;
        protected IWorkItem CurrentWorkItem { get; private set; }
        readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        readonly object _timeoutLock = new object();
        bool _timedOut;

        public Guid Id { get; protected set; }
        public bool IsDisposing { get; protected set; }
        public Thread Thread { get; protected set; }

        public IWorkPool WorkPool { get; protected set; }

        public WorkerStatus Status { get; protected set; }

        public Worker(IWorkPool workPool, ThreadPriority priority = ThreadPriority.Normal)
        {
            this.WorkPool = workPool;
            this.Id = Guid.NewGuid();
            this.Status = WorkerStatus.Stopped;
            this.Thread = new Thread(this.WorkerProcess);
            this.Thread.IsBackground = true;
            this.Thread.Priority = priority;
            this.logger = JobManGlobals.LoggerFactory.CreateLogger<Worker>();
        }

        protected void UpdateWorkItemExecutionState(IWorkItem workItem, WorkItemStatus status, long processTimeMs, int retryCount, bool reschedule)
        {
            workItem.Definition.Status = status;
            workItem.Definition.LastExecuteTime = JobManGlobals.Time.Now;
            workItem.Definition.ProcessTimeMs = processTimeMs;
            workItem.Definition.RetryCount = retryCount;
            this.WorkPool.UpdateStatus(workItem);
        }

        protected void Execute(IWorkItem workItem)
        {
            Stopwatch sw = null;
            Timer timeoutTimer = null;
            this._timedOut = false;
            try
            {
                this.logger?.Log(LogLevel.Debug, $"Execute: {workItem.Definition.Data.MethodName}");

                this.CurrentWorkItem = workItem;
                this.Status = WorkerStatus.Running;

                workItem.Definition.RetryCount++;
                this.WorkPool.Options.JobExecutionFilter.PreExecute(this, workItem);

                sw = Stopwatch.StartNew();

                this.UpdateWorkItemExecutionState(workItem, WorkItemStatus.Processing, 0, workItem.Definition.RetryCount, false);

                TimeSpan executionTimeout = this.WorkPool.Options.ExecutionPolicy?.ExecutionTimeout ?? TimeSpan.MaxValue;
                if (executionTimeout > TimeSpan.Zero && executionTimeout != TimeSpan.MaxValue)
                {
                    timeoutTimer = new Timer(_ =>
                    {
                        lock (this._timeoutLock)
                        {
                            if (this.CurrentWorkItem != workItem || this._timedOut)
                                return;

                            this._timedOut = true;
                            this.logger?.LogError($"Work timeout ({this.WorkPool.Name}); {workItem.Definition.Id} / {workItem.Definition.Data?.MethodName}");
                            workItem.Definition.Description = "ExecutionTimeout";
                            this.UpdateWorkItemExecutionState(workItem, WorkItemStatus.Fail, sw?.ElapsedMilliseconds ?? 0, workItem.Definition.RetryCount, true);
                        }
                    }, null, executionTimeout, Timeout.InfiniteTimeSpan);
                }

                workItem.Job.Execute();

                sw.Stop();

                lock (this._timeoutLock)
                {
                    if (this._timedOut)
                        throw new TimeoutException($"ExecutionTimeout ({this.WorkPool.Name}); {workItem.Definition.Id}");

                    this.UpdateWorkItemExecutionState(workItem, WorkItemStatus.Completed, sw.ElapsedMilliseconds, workItem.Definition.RetryCount, true);
                }

                this.WorkPool.Options.JobExecutionFilter.PostExecute(this, workItem);
            }
            catch (Exception ex)
            {
                if (sw != null && sw.IsRunning)
                    sw.Stop();

                lock (this._timeoutLock)
                {
                    if (!this._timedOut)
                        this.UpdateWorkItemExecutionState(workItem, WorkItemStatus.Fail, sw?.ElapsedMilliseconds ?? 0, workItem.Definition.RetryCount, true);
                }

                this.logger?.LogError(ex, $"Execute failed: {workItem.Definition.Data?.MethodName}");
                throw;
            }
            finally
            {
                timeoutTimer?.Dispose();
                this.CurrentWorkItem = null;
                if (this.Status != WorkerStatus.WaitingStop)
                    this.Status = WorkerStatus.Idle;
            }
        }

        protected void WorkerProcess()
        {
            while (this.Status != WorkerStatus.Terminated)
            {
                IWorkItem workItem = null;
                try
                {
                    if (this.Status == WorkerStatus.Idle)
                    {
                        workItem = this.WorkPool.GetWorkItemOrWait(this._lifetime.Token);
                        if (workItem == null)
                        {
                            if (this._lifetime.IsCancellationRequested || this.Status == WorkerStatus.Terminated)
                                break;

                            this._lifetime.Token.WaitHandle.WaitOne(100);
                        }
                        else
                        {
                            this.Execute(workItem);
                        }
                    }
                    else
                    {
                        this._lifetime.Token.WaitHandle.WaitOne(100);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    this.Status = WorkerStatus.Idle;
                    if (workItem == null)
                    {
                        this.logger?.LogError(ex, $"Worker ({this.Id}) failure without work item");
                        continue;
                    }

                    if (workItem.Definition.Status != WorkItemStatus.Fail)
                        this.UpdateWorkItemExecutionState(workItem, WorkItemStatus.Fail, 0, workItem.Definition.RetryCount, true);

                    JobExecutionFilterFailureResult ffresult = this.WorkPool.Options.JobExecutionFilter.Failure(this, workItem, ex, workItem.Definition.RetryCount);
                    JobManGlobals.Server.Options.PolicyExecutor.ExecuteFailurePolicy(this, workItem, ex, workItem.Definition.RetryCount, ffresult);
                }
            }
        }

        public void Start()
        {
            this.Status = WorkerStatus.Idle;
            if (this.Thread.ThreadState.HasFlag(ThreadState.Unstarted))
                this.Thread.Start();
        }

        public async Task StopAsync()
        {
            this.Status = WorkerStatus.WaitingStop;

            while (this.CurrentWorkItem != null)
                await Task.Delay(50);

            this.Status = WorkerStatus.Stopped;
        }

        public void Dispose()
        {
            this.IsDisposing = true;
            this.StopAsync().GetAwaiter().GetResult();
            this.Status = WorkerStatus.Terminated;
            this._lifetime.Cancel();
            if (this.Thread.IsAlive)
                this.Thread.Join(TimeSpan.FromSeconds(5));
            this.IsDisposing = false;
        }

        public async Task DisposeAsync()
        {
            this.IsDisposing = true;
            await this.StopAsync();
            this.Status = WorkerStatus.Terminated;
            this._lifetime.Cancel();
            if (this.Thread.IsAlive)
                this.Thread.Join(TimeSpan.FromSeconds(5));
            this.IsDisposing = false;
        }
    }
}
