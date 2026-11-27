using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ACCloud.DocumentStudio.UnitTests.Postgres;

/// <summary>API en memoria contra documentstudio_test, con clave de administrador.</summary>
internal static class PostgresApi
{
    public const string AdminKey = "clave-de-administrador-para-pruebas-0123456789";

    public static WebApplicationFactory<Program> Configure(
        WebApplicationFactory<Program> factory,
        Action<IWebHostBuilder>? extra = null)
    {
        return factory.WithWebHostBuilder(builder =>
        {
            builder
                .UseEnvironment("Testing")
                .UseSetting("ConnectionStrings:DocumentStudio", PostgresTestDatabase.ConnectionString ?? string.Empty)
                .UseSetting("Storage:LocalPath", Path.Combine(Path.GetTempPath(), "documentstudio-tests", "postgres-api"))
                .UseSetting("Storage:SigningKey", new string('s', 40))
                .UseSetting("Admin:ApiKey", AdminKey);

            extra?.Invoke(builder);
        });
    }

    public static HttpClient Admin(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", AdminKey);
        return client;
    }

    /// <summary>Crea un workspace y devuelve su id, su primera key y un cliente que la usa.</summary>
    public static async Task<(Guid WorkspaceId, string Key, HttpClient Client)> CreateWorkspaceAsync(
        WebApplicationFactory<Program> factory)
    {
        var response = await Admin(factory).PostAsJsonAsync(
            "/api/admin/workspaces",
            new { name = "Pruebas " + Guid.NewGuid().ToString("N")[..8] });

        response.EnsureSuccessStatusCode();

        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var key = created.GetProperty("apiKey").GetProperty("key").GetString()!;

        return (created.GetProperty("workspace").GetProperty("id").GetGuid(), key, ClientFor(factory, key));
    }

    public static HttpClient ClientFor(WebApplicationFactory<Program> factory, string key)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-API-Key", key);
        return client;
    }

    public static async Task<Guid> CreateTemplateAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/templates/from-builtin",
            new { builtIn = "cfdi-factura", name = "Factura " + Guid.NewGuid().ToString("N")[..8] });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
