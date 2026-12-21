using System.Text.Json;

namespace JobMan.Tests;

internal static class TestConfiguration
{
    static readonly JsonElement root = LoadRoot();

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
        if (!root.TryGetProperty("ConnectionStrings", out JsonElement connectionStrings))
            return null;
        if (!connectionStrings.TryGetProperty(name, out JsonElement value))
            return null;
        return value.GetString();
    }
}
