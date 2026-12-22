using JobMan.Storage.MemoryStorage;
using System;
using System.Collections.Generic;
using System.Text;

namespace JobMan;

public static class JobmanDefaultPreset1
{
    public const string POOL_Default = WorkPoolOptions.POOL_DEFAULT;
    public const string POOL_Low = "Low";
    public const string POOL_Lowest = "Lowest";
    public const string POOL_Indexing = "Indexing";
    public const string POOL_Signals = "Signals";
    public const string POOL_Mail = "Mail";
    public const string POOL_Notification = "Notification";
    public const string POOL_LowestInMemory = "LowestInMemory";

    public static IWorkServerOptions AddPresetPoolOptions(IWorkServerOptions opt, int defaultThreadCount)
    {
        opt.CheckDefaultPool();

        var defaultPoolOptions = opt[POOL_Default];
        defaultPoolOptions.ThreadCount = defaultThreadCount;

        opt.AddPool(POOL_Low.ToString(),
            popt =>
            {
                popt.ThreadCount = defaultThreadCount / 2;
                popt.Priority = ThreadPriority.BelowNormal;
            });

        opt.AddPool(POOL_Lowest.ToString(),
            popt =>
            {
                popt.ThreadCount = 1;
                popt.Priority = ThreadPriority.Lowest;
            });

        opt.AddPool(POOL_Indexing.ToString(),
            popt =>
            {
                popt.ThreadCount = 2;
                popt.IdlePeriod = new TimeSpan(0, 0, 2, 30, 0);
                popt.Priority = ThreadPriority.Lowest;
            });

        opt.AddPool(POOL_Signals.ToString(),
            popt =>
            {
                popt.ThreadCount = 8;
                popt.IdlePeriod = new TimeSpan(0, 0, 0, 0, 50);
                //popt.PreProcessBufferLenght = 1000;
                popt.Priority = ThreadPriority.AboveNormal;
                popt.UseInMemoryStorage();
            });

        opt.AddPool(POOL_Mail.ToString(),
           popt =>
           {
               popt.ThreadCount = 2;
               popt.IdlePeriod = new TimeSpan(0, 0, 2, 30, 0);
               popt.Priority = ThreadPriority.BelowNormal;
           });

        opt.AddPool(POOL_Notification.ToString(),
          popt =>
          {
              popt.ThreadCount = 2;
              popt.IdlePeriod = new TimeSpan(0, 0, 0, 15, 0);
              popt.Priority = ThreadPriority.BelowNormal;
              popt.UseInMemoryStorage();
          });

        opt.AddPool(POOL_LowestInMemory.ToString(),
          popt =>
          {
              popt.ThreadCount = 2;
              popt.IdlePeriod = new TimeSpan(0, 0, 0, 15, 0);
              popt.Priority = ThreadPriority.BelowNormal;
              popt.ShowInUi = false;
              popt.UseInMemoryStorage();
          });


        return opt;
    }


    public static IWorkServerOptions AddPresetPoolOptions(IWorkServerOptions opt,
                int defaultThreadCount,
                int? lowThreadCount = null,
                int? lowestThreadCount = null,
                int? indexingThreadCount = null,
                int? signalsThreadCount = null,
                int? mailThreadCount = null,
                int? notificationThreadCount = null
                )
    {
        opt.CheckDefaultPool();

        var defaultPoolOptions = opt[POOL_Default];
        defaultPoolOptions.ThreadCount = defaultThreadCount;

        opt.AddPool(POOL_Low.ToString(),
            popt =>
            {
                popt.ThreadCount = lowThreadCount == null ? defaultThreadCount / 2 : lowThreadCount.Value;
                popt.Priority = ThreadPriority.BelowNormal;
            });

        opt.AddPool(POOL_Lowest.ToString(),
            popt =>
            {
                popt.ThreadCount = lowestThreadCount == null ? 1 : lowestThreadCount.Value;
                popt.Priority = ThreadPriority.Lowest;
            });

        opt.AddPool(POOL_Indexing.ToString(),
            popt =>
            {
                popt.ThreadCount = indexingThreadCount == null ? 2 : indexingThreadCount.Value;
                popt.IdlePeriod = new TimeSpan(0, 0, 2, 30, 0);
                popt.Priority = ThreadPriority.Lowest;
            });

        opt.AddPool(POOL_Signals.ToString(),
            popt =>
            {
                popt.ThreadCount = signalsThreadCount == null ? 8 : signalsThreadCount.Value;
                popt.IdlePeriod = new TimeSpan(0, 0, 0, 0, 50);
                //popt.PreProcessBufferLenght = 1000;
                popt.Priority = ThreadPriority.AboveNormal;
                popt.UseInMemoryStorage();
            });

        opt.AddPool(POOL_Mail.ToString(),
           popt =>
           {
               popt.ThreadCount = mailThreadCount == null ? 2 : mailThreadCount.Value;
               popt.IdlePeriod = new TimeSpan(0, 0, 2, 30, 0);
               popt.Priority = ThreadPriority.BelowNormal;
           });

        opt.AddPool(POOL_Notification.ToString(),
          popt =>
          {
              popt.ThreadCount = notificationThreadCount == null ? 2 : notificationThreadCount.Value;
              popt.IdlePeriod = new TimeSpan(0, 0, 0, 15, 0);
              popt.Priority = ThreadPriority.BelowNormal;
              popt.UseInMemoryStorage();
          });

        opt.AddPool(POOL_LowestInMemory.ToString(),
          popt =>
          {
              popt.ThreadCount = 2;
              popt.IdlePeriod = new TimeSpan(0, 0, 0, 15, 0);
              popt.Priority = ThreadPriority.BelowNormal;
              popt.ShowInUi = false;
              popt.UseInMemoryStorage();
          });


        return opt;
    }
}