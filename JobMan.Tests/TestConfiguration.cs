using Microsoft.Data.SqlClient;
using System.Text.Json;

namespace JobMan.Tests;

internal static class TestConfiguration
{
    static readonly JsonElement root = LoadRoot();
    static readonly Lazy<string> sqlServerConnectionString = new Lazy<string>(ResolveSqlServerConnectionString);
    static readonly Lazy<string> postgresqlConnectionString = new Lazy<string>(ResolvePostgreSqlConnectionString);

    static JsonElement LoadRoot()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(path))
            throw new FileNotFoundException("Test configuration file was not found.", path);
        string json = File.ReadAllText(path);
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    public static string GetConnectionString(string name)
    {
        if (string.Equals(name, "SqlServer", StringComparison.OrdinalIgnoreCase))
            return sqlServerConnectionString.Value;
        if (string.Equals(name, "PostgreSql", StringComparison.OrdinalIgnoreCase))
            return postgresqlConnectionString.Value;
        return ReadConfiguredConnectionString(name);
    }

    static string ReadConfiguredConnectionString(string name)
    {
        string environmentName = "JOBMAN_TEST_" + name.ToUpperInvariant();
        string environmentValue = Environment.GetEnvironmentVariable(environmentName);
        if (!string.IsNullOrWhiteSpace(environmentValue))
            return environmentValue;
        if (!root.TryGetProperty("ConnectionStrings", out JsonElement connectionStrings))
            return null;
        if (!connectionStrings.TryGetProperty(name, out JsonElement value))
            return null;
        string configured = value.GetString();
        return string.IsNullOrWhiteSpace(configured) ? null : configured;
    }

    static string ResolveSqlServerConnectionString()
    {
        string configured = ReadConfiguredConnectionString("SqlServer");
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;
        return ProbeLocalSqlServer();
    }

    static string ResolvePostgreSqlConnectionString()
    {
        return ReadConfiguredConnectionString("PostgreSql");
    }

    static string ProbeLocalSqlServer()
    {
        const string masterConnectionString = @"Server=.\SQLEXPRESS;Database=master;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=2";
        const string testConnectionString = @"Server=.\SQLEXPRESS;Database=JobMan_Tests;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";
        try
        {
            using SqlConnection connection = new SqlConnection(masterConnectionString);
            connection.Open();
            using SqlCommand command = connection.CreateCommand();
            command.CommandText = "IF DB_ID(N'JobMan_Tests') IS NULL CREATE DATABASE [JobMan_Tests];";
            command.ExecuteNonQuery();
            return testConnectionString;
        }
        catch
        {
            return null;
        }
    }
}
