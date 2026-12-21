using System;

namespace JobMan.Policies
{
    public class DefaultPolicyExecutor : IJobExecutionFilter, IPolicyExecutor
    {
        public int Index { get; set; } = 100000;

        public void Failure(IWorker worker, IWorkItem item, Exception ex, int retryCount, ref JobExecutionFilterFailureResult filterFailureResult)
        {
            IExecutionPolicy ePol = worker.WorkPool.Options.ExecutionPolicy;

            if (filterFailureResult.Handled)
                return;

            filterFailureResult.ReTry = retryCount < ePol.FailureRetryCount;
        }

        public void ExecuteFailurePolicy(IWorker worker, IWorkItem item, Exception ex, int retryCount, JobExecutionFilterFailureResult ffres)
        {
            if (ffres.ReTry)
            {
                IExecutionPolicy ePol = worker.WorkPool.Options.ExecutionPolicy;

                int delayMs = 100;
                if (ePol.FailureRetryWaitTimes != null && ePol.FailureRetryWaitTimes.Length > 0)
                {
                    if (ePol.FailureRetryWaitTimes.Length > item.Definition.RetryCount - 1)
                        delayMs = ePol.FailureRetryWaitTimes[item.Definition.RetryCount - 1];
                    else
                        delayMs = ePol.FailureRetryWaitTimes.Last();
                }

                item.Definition.Status = WorkItemStatus.WaitingProcess;
                item.Definition.NextExecuteTime = JobManGlobals.Time.Now.AddMilliseconds(delayMs);
                worker.WorkPool.UpdateStatus(item);
            }
        }

        public void PostExecute(IWorker worker, IWorkItem item)
        {
        }

        public void PreExecute(IWorker worker, IWorkItem item)
        {
        }
    }
}
