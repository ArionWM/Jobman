using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Channels;

namespace JobMan
{
    public class WorkPool : IWorkPool, IJobExecutionFilter
    {
        private bool disposedValue;
        private DateTimeOffset _lastMetricUpdate = DateTimeOffset.MinValue;
        private int _bufferCount;
        readonly object _bufferLock = new object();
        readonly object _queueWaitLock = new object();
        readonly Channel<IWorkItem> _preProcessBuffer = Channel.CreateUnbounded<IWorkItem>(new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = false
        });
        CancellationTokenSource _queueWait = new CancellationTokenSource();

        protected ConcurrentDictionary<Guid, IWorker> _workers = new ConcurrentDictionary<Guid, IWorker>();
        protected Thread _managerThread;
        protected Thread _metricsThread;
        protected IWorkServer _server;
        protected IWorker[] EnabledWorkers { get { return this.Workers.Where(wrk => wrk.Status != WorkerStatus.Terminated).ToArray(); } }
        protected ILogger logger;

        public int Index { get; set; } = 1000;
        public IWorkPoolOptions Options { get; protected set; }
        public string Name { get; protected set; }
        public int EnabledWorkerCount { get { return this.Workers.Count(wrk => wrk.Status != WorkerStatus.Terminated && !wrk.IsDisposing); } }
        public int PreProcessBufferCount => this.BufferCount;
        public IEnumerable<IWorker> Workers => _workers.Values;
        public WorkPoolStatus Status { get; protected set; }
        public WorkPoolMetrics Metrics { get; }
        public Exception LastError { get; protected set; }
        public event Action<IWorkPool> MetricsUpdated;

        int BufferCount => Volatile.Read(ref _bufferCount);

        public WorkPool(IWorkServer server, IWorkPoolOptions options)
        {
            this.logger = JobManGlobals.LoggerFactory.CreateLogger<WorkPool>();
            this._server = server;
            this.Options = options;
            this.Name = options.Name;
            this.Status = WorkPoolStatus.Stopped;
            this.Metrics = new WorkPoolMetrics(this.Name);

            _managerThread = new Thread(this.ManagerThread);
            _managerThread.IsBackground = true;
            _managerThread.Priority = this.Options.Priority;
            _managerThread.Start();

            _metricsThread = new Thread(this.MetricsThread);
            _metricsThread.IsBackground = true;
            _metricsThread.Priority = ThreadPriority.Lowest;
            _metricsThread.Start();

            this.Metrics.DataShift += Metrics_DataShift;
            this.CheckStorage();
        }

        public void EnqueueDirect(IWorkItem item)
        {
            if (!this._preProcessBuffer.Writer.TryWrite(item))
                throw new InvalidOperationException($"Workpool ({this.Name}) preprocess channel rejected the item.");
            Interlocked.Increment(ref _bufferCount);
        }

        public bool CanEnqueueDirect(IWorkItemDefinition item)
        {
#if DEBUG
            this.logger.LogDebug($"Workpool / CanEnqueueDirect ({this.Name}); {item.Id} / {item.Data.MethodName}");
#endif
            lock (this._bufferLock)
            {
                if (this.Status == WorkPoolStatus.Active && this.BufferCount < this.Options.PreProcessBufferLenght && item.Pool == this.Name)
                {
                    item.Status = WorkItemStatus.Enqueued;
                    IWorkItem witem = this._server.Options.WorkItemFactory.Create(item);
                    this.EnqueueDirect(witem);
                    return true;
                }
            }

            return false;
        }

        protected void CheckPreProcessBuffer()
        {
            if (this.BufferCount < this.Options.PreProcessBufferLenght)
            {
                int diff = this.Options.PreProcessBufferLenght - this.BufferCount;
                IWorkItemDefinition[] items = this.Options.Storage.PeekOrWait(diff, this.Options.Name, Convert.ToInt32(this.Options.IdlePeriod.TotalMilliseconds), CancellationToken.None);
                foreach (IWorkItemDefinition item in items)
                    try
                    {
#if DEBUG
                        this.logger.LogDebug($"Workpool ({this.Name}), peek from storage: {item.Id}");
#endif
                        IWorkItem witem = this._server.Options.WorkItemFactory.Create(item);
                        this.EnqueueDirect(witem);
                    }
                    catch (Exception ex)
                    {
                        this.logger.LogError(ex, $"Workpool ({this.Name}), peek create failed; {item.Id}");
                        this.DoFail(item, ex);
                    }
            }

            this.Metrics.SetWaiting(this.BufferCount);
        }

        protected async Task DoMetricsUpdatedEvent()
        {
            this.MetricsUpdated?.Invoke(this);
            await Task.CompletedTask;
        }

        protected void DoFail(IWorkItemDefinition itemDefinition, Exception ex)
        {
            this.logger.LogError(ex, $"Workpool ({this.Name}), FAIL; {itemDefinition.Id}");
            itemDefinition.Status = WorkItemStatus.Fail;
            if (itemDefinition.Description != "ExecutionTimeout")
                itemDefinition.Description = ex.Message;
            this.Options.Storage.UpdateStatus(itemDefinition);
        }

        protected void Metrics_DataShift()
        {
            _ = this.DoMetricsUpdatedEvent();
        }

        protected IWorker AddWorker()
        {
            IWorker worker = new Worker(this, this.Options.Priority);
            this._workers.TryAdd(worker.Id, worker);
            worker.Start();
            return worker;
        }

        protected void RemoveWorker(IWorker worker)
        {
            try
            {
                worker.DisposeAsync().GetAwaiter().GetResult();
                this._workers.TryRemove(worker.Id, out _);
            }
            catch (Exception ex)
            {
                this.LastError = ex;
                this.logger.LogError(ex, $"Workpool ({this.Name}), RemoveWorker failed; {worker.Id}");
            }
        }

        protected void CheckWorkers()
        {
            if (this.Status == WorkPoolStatus.Active)
            {
                foreach (IWorker worker in this.Workers)
                {
                    if (this.Status != WorkPoolStatus.Active)
                        break;

                    if (worker.Status == WorkerStatus.Stopped && !worker.IsDisposing)
                        worker.Start();
                }
            }

            while (this._workers.Count < this.Options.ThreadCount)
            {
                this.AddWorker();
                this.UpdateMetrics();
            }

            if (this.EnabledWorkerCount > this.Options.ThreadCount)
            {
                IWorker worker = this.Workers.FirstOrDefault(wrk => wrk.Status != WorkerStatus.Terminated && !wrk.IsDisposing);
                if (worker != null)
                {
                    this.RemoveWorker(worker);
                    this.UpdateMetrics();
                }
            }
        }

        protected void UpdateMetrics()
        {
            if (_lastMetricUpdate != JobManGlobals.Time.Now.WithSecond())
            {
                this.Metrics.WorkerCount = this.Workers.Count(wrk => wrk.Status.IsActive());
                this.Metrics.Status = this.Status;
                _ = this.Metrics.Add(0, 0, this.BufferCount);
                _lastMetricUpdate = JobManGlobals.Time.Now.WithSecond();
            }
        }

        protected void ManagerThread()
        {
            while (this.Status != WorkPoolStatus.Terminated)
            {
                try
                {
                    if (this.Status == WorkPoolStatus.Active)
                    {
                        this.CheckPreProcessBuffer();
                        this.CheckWorkers();
                    }

                    this.UpdateMetrics();
                    if (this.Status == WorkPoolStatus.Stopped)
                        Thread.Sleep(1000);
                    else
                        Thread.Sleep(50);
                }
                catch (Exception ex)
                {
                    this.LastError = ex;
                    this.logger.LogError(ex, $"Workpool ({this.Name}), ManagerThread");
                    Thread.Sleep(1000);
                }
            }
        }

        protected void MetricsThread()
        {
            while (this.Status != WorkPoolStatus.Terminated)
            {
                try
                {
                    this.UpdateMetrics();
                    Thread.Sleep(2000);
                }
                catch (Exception ex)
                {
                    this.LastError = ex;
                    this.logger.LogError(ex, $"Workpool ({this.Name}), MetricsThread");
                    Thread.Sleep(1000);
                }
            }
        }

        public IWorkItem GetWorkItemOrWait(CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
                return null;

            while (true)
            {
                if (this._preProcessBuffer.Reader.TryRead(out IWorkItem wItem))
                {
                    Interlocked.Decrement(ref _bufferCount);
                    return wItem;
                }

                if (cancellationToken.IsCancellationRequested)
                    return null;

                if (this.Status != WorkPoolStatus.Active)
                    return null;

                CancellationToken queueWaitToken;
                lock (this._queueWaitLock)
                    queueWaitToken = this._queueWait.Token;

                try
                {
                    using CancellationTokenSource linkedWait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, queueWaitToken);
                    bool canRead = this._preProcessBuffer.Reader.WaitToReadAsync(linkedWait.Token).AsTask().GetAwaiter().GetResult();
                    if (!canRead)
                        return null;
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
            }
        }

        public void UpdateStatus(IWorkItem workItem)
        {
            this.Options.Storage.UpdateStatus(workItem.Definition);
        }

        public async Task StartAsync()
        {
            if (this.Status != WorkPoolStatus.Active)
            {
                this.ResetQueueWait();
                this.Status = WorkPoolStatus.Active;

                if (this.Options.Storage == null)
                    throw new InvalidOperationException("Storage is not set");

                this._server.Options.JobExecutionFilter.Add(this);
                this.Options.Storage.RegisterDirectEnqueueCheck(this);
                this.CheckWorkers();
                this.UpdateMetrics();
            }

            await Task.CompletedTask;
        }

        public async Task StopAsync()
        {
            this.Status = WorkPoolStatus.WaitingStop;
            this.CancelQueueWait();
            this.ReturnBufferedItemsToStorage();

            while (!this.Workers.All(wrk => wrk.Status == WorkerStatus.Stopped || wrk.Status == WorkerStatus.Terminated))
            {
                foreach (IWorker worker in this.EnabledWorkers)
                {
                    if (worker.Status != WorkerStatus.Stopped && worker.Status != WorkerStatus.Terminated)
                        await worker.StopAsync();
                }

                await Task.Delay(50);
            }

            this._server.Options.JobExecutionFilter.Remove(this);
            this.Status = WorkPoolStatus.Stopped;
            this.UpdateMetrics();
        }

        void ReturnBufferedItemsToStorage()
        {
            while (this._preProcessBuffer.Reader.TryRead(out IWorkItem workItem))
            {
                Interlocked.Decrement(ref _bufferCount);
                workItem.Definition.Status = WorkItemStatus.WaitingProcess;
                this.Options.Storage.UpdateStatus(workItem.Definition);
            }
        }

        void ResetQueueWait()
        {
            lock (this._queueWaitLock)
            {
                if (this._queueWait != null && !this._queueWait.IsCancellationRequested)
                    return;

                CancellationTokenSource previous = this._queueWait;
                this._queueWait = new CancellationTokenSource();
                previous?.Dispose();
            }
        }

        void CancelQueueWait()
        {
            lock (this._queueWaitLock)
            {
                if (this._queueWait != null && !this._queueWait.IsCancellationRequested)
                    this._queueWait.Cancel();
            }
        }

        public void PreExecute(IWorker worker, IWorkItem item)
        {
        }

        public void PostExecute(IWorker worker, IWorkItem item)
        {
            if (worker.WorkPool == this)
                _ = this.Metrics.Add(1, 0, this.BufferCount);
        }

        public void Failure(IWorker worker, IWorkItem item, Exception ex, int retryCount, ref JobExecutionFilterFailureResult filterFailureResult)
        {
            if (worker.WorkPool == this)
            {
                _ = this.Metrics.Add(0, 1, this.BufferCount);
                this.DoFail(item.Definition, ex);
            }
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    this.Status = WorkPoolStatus.Terminated;
                    this.CancelQueueWait();
                    _managerThread.Join();
                    _metricsThread.Join();
                }

                disposedValue = true;
            }
        }

        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}
