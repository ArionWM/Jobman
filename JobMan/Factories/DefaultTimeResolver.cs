using NCrontab;
using System;

namespace JobMan.Factories
{
    public class DefaultTimeResolver : ITimeResolver
    {
        public virtual DateTimeOffset Now => DateTimeOffset.UtcNow;

        public virtual DateTimeOffset GetNextOccurrence(string cronExpression, DateTimeOffset startTime)
        {
            CrontabSchedule crontabSchedule = CrontabSchedule.Parse(cronExpression);
            DateTime next = crontabSchedule.GetNextOccurrence(startTime.UtcDateTime);
            return new DateTimeOffset(DateTime.SpecifyKind(next, DateTimeKind.Utc));
        }
    }
}
