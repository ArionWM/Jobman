using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Data;

namespace JobMan;
public static class StorageExtensions
{
    public static T GetField<T>(this IDataRecord record, string columnName, bool throwExceptionIfNotExist = false)
    {
        int ordinal;
        try
        {
            ordinal = record.GetOrdinal(columnName);
        }
        catch (IndexOutOfRangeException)
        {
            if (throwExceptionIfNotExist)
                throw new ArgumentNullException(columnName);
            return default;
        }

        if (record.IsDBNull(ordinal))
        {
            if (throwExceptionIfNotExist)
                throw new ArgumentNullException(columnName);
            return default;
        }

        object objValue = record.GetValue(ordinal);
        if (objValue is string strVal)
            objValue = strVal.Trim();

        if (typeof(T) == typeof(DateTimeOffset))
            return (T)(object)objValue.ToDateTimeOffset();

        if (typeof(T).IsEnum)
            return (T)Enum.ToObject(typeof(T), objValue);

        Type targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (targetType != objValue.GetType() && objValue is IConvertible)
            return (T)Convert.ChangeType(objValue, targetType);

        return (T)objValue;
    }

    public static IWorkItemDefinition MapToWorkItemDefinition(this IDataRecord record)
    {
        IWorkItemDefinition workItemDefinition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create();
        workItemDefinition.Id = record.GetField<long>(nameof(IWorkItemDefinition.Id));
        workItemDefinition.Schedule = record.GetField<Guid>(nameof(IWorkItemDefinition.Schedule));
        workItemDefinition.Type = record.GetField<WorkItemType>(nameof(IWorkItemDefinition.Type));
        workItemDefinition.Pool = record.GetField<string>(nameof(IWorkItemDefinition.Pool));
        workItemDefinition.Cron = record.GetField<string>(nameof(IWorkItemDefinition.Cron));
        workItemDefinition.Tag = record.GetField<string>(nameof(IWorkItemDefinition.Tag));
        workItemDefinition.LastExecuteTime = record.GetField<DateTimeOffset>(nameof(IWorkItemDefinition.LastExecuteTime));
        workItemDefinition.NextExecuteTime = record.GetField<DateTimeOffset>(nameof(IWorkItemDefinition.NextExecuteTime));
        workItemDefinition.Status = record.GetField<WorkItemStatus>(nameof(IWorkItemDefinition.Status));
        workItemDefinition.ProcessTimeMs = record.GetField<long>(nameof(IWorkItemDefinition.ProcessTimeMs));
        workItemDefinition.RetryCount = record.GetField<int>(nameof(IWorkItemDefinition.RetryCount));
        workItemDefinition.Description = record.GetField<string>(nameof(IWorkItemDefinition.Description));

        string dataStr = record.GetField<string>(nameof(IWorkItemDefinition.Data));
        if (!string.IsNullOrWhiteSpace(dataStr))
            workItemDefinition.Data = JobManGlobals.WorkServerOptions.WorkItemDefinitionSerializer.FromJson(dataStr);

        return workItemDefinition;
    }

    public static void MarkFail(IWorkItemStorage storage, long id, string description)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentNullException(nameof(description));

        IWorkItemDefinition mock = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create();
        mock.Id = id;
        mock.Status = WorkItemStatus.Fail;
        mock.Description = description;
        storage.UpdateStatus(mock);
    }

    public static IWorkItemDefinition[] MapToWorkItemDefinitions(this IDataReader reader, IWorkItemStorage storage, ILogger logger)
    {
        List<IWorkItemDefinition> items = new List<IWorkItemDefinition>();
        while (reader.Read())
        {
            long id = 0;
            try
            {
                id = reader.GetField<long>(nameof(IWorkItemDefinition.Id), true);
                items.Add(reader.MapToWorkItemDefinition());
            }
            catch (Exception ex)
            {
                logger.LogError(ex, ex.Message);
                if (id > 0)
                    MarkFail(storage, id, ex.Message);
            }
        }

        return items.ToArray();
    }

    public static void NormalizeListRange(ref int skip, ref int take)
    {
        if (skip < 0)
            skip = 0;
        if (take <= 0)
            take = 50;
        if (take > 200)
            take = 200;
    }

    public static IWorkItemDefinition MapToWorkItemDefinitionReadOnly(this IDataRecord record, ILogger logger)
    {
        try
        {
            return record.MapToWorkItemDefinition();
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, ex.Message);
            try
            {
                IWorkItemDefinition workItemDefinition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create();
                workItemDefinition.Id = record.GetField<long>(nameof(IWorkItemDefinition.Id));
                workItemDefinition.Schedule = record.GetField<Guid>(nameof(IWorkItemDefinition.Schedule));
                workItemDefinition.Type = record.GetField<WorkItemType>(nameof(IWorkItemDefinition.Type));
                workItemDefinition.Pool = record.GetField<string>(nameof(IWorkItemDefinition.Pool));
                workItemDefinition.Cron = record.GetField<string>(nameof(IWorkItemDefinition.Cron));
                workItemDefinition.Tag = record.GetField<string>(nameof(IWorkItemDefinition.Tag));
                workItemDefinition.LastExecuteTime = record.GetField<DateTimeOffset>(nameof(IWorkItemDefinition.LastExecuteTime));
                workItemDefinition.NextExecuteTime = record.GetField<DateTimeOffset>(nameof(IWorkItemDefinition.NextExecuteTime));
                workItemDefinition.Status = record.GetField<WorkItemStatus>(nameof(IWorkItemDefinition.Status));
                workItemDefinition.ProcessTimeMs = record.GetField<long>(nameof(IWorkItemDefinition.ProcessTimeMs));
                workItemDefinition.RetryCount = record.GetField<int>(nameof(IWorkItemDefinition.RetryCount));
                workItemDefinition.Description = record.GetField<string>(nameof(IWorkItemDefinition.Description));
                return workItemDefinition;
            }
            catch (Exception mapEx)
            {
                logger?.LogError(mapEx, mapEx.Message);
                return null;
            }
        }
    }

    public static IWorkItemDefinition[] MapToWorkItemDefinitionsReadOnly(this IDataReader reader, ILogger logger)
    {
        List<IWorkItemDefinition> items = new List<IWorkItemDefinition>();
        while (reader.Read())
        {
            IWorkItemDefinition item = reader.MapToWorkItemDefinitionReadOnly(logger);
            if (item != null)
                items.Add(item);
        }

        return items.ToArray();
    }

    public static T To<T>(this DataRow row, string columnName, bool throwExceptionIfNotExist = false)
    {
        if (!row.Table.Columns.Contains(columnName))
        {
            if (throwExceptionIfNotExist)
                throw new ArgumentNullException(columnName);
            return default;
        }

        object objValue = row[columnName];
        if (Convert.IsDBNull(objValue))
        {
            if (throwExceptionIfNotExist)
                throw new ArgumentNullException(columnName);
            return default;
        }

        if (objValue is string strVal)
            objValue = strVal?.Trim();

        if (typeof(T) == typeof(DateTimeOffset))
            return (T)(object)objValue.ToDateTimeOffset();

        if (typeof(T).IsEnum)
            return (T)Enum.ToObject(typeof(T), objValue);

        return (T)objValue;
    }
}
