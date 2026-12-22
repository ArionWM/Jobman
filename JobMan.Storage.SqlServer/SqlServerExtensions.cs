using JobMan.Storage.SqlServer;

namespace JobMan;

public static class SqlServerExtensions
{


    static SqlServerExtensions()
    {

    }

    public static IWorkPoolOptions UseSqlServerStorage(this IWorkPoolOptions options, string connectionString)
    {
        SqlServerNativeStorage sqlServerStorage = new SqlServerNativeStorage(connectionString);
        options.Storage = sqlServerStorage;
        return options;
    }

    public static IWorkServerOptions UseSqlServerStorage(this IWorkServerOptions options, string connectionString)
    {
        SqlServerNativeStorage sqlServerStorage = new SqlServerNativeStorage(connectionString);
        foreach (IWorkPoolOptions poolOptions in options.PoolOptions)
            if (poolOptions.Storage == null)
                poolOptions.Storage = sqlServerStorage;

        return options;
    }



}
