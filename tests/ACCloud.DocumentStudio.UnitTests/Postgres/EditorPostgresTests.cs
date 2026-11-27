using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ACCloud.DocumentStudio.UnitTests.Postgres;

/// <summary>Sesiones del editor contra PostgreSQL real.</summary>
[Collection(PostgresCollection.Name)]
public sealed class EditorPostgresTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public EditorPostgresTests(WebApplicationFactory<Program> factory)
    {
        _factory = PostgresApi.Configure(factory, builder => builder.UseSetting("Editor:SigningKey", new string('e', 40)));
    }

    private HttpClient SessionClient(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonElement> CreateSessionAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/v1/editor-sessions", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [PostgresFact]
    public async Task Workspace_Session_Works_Like_The_Key_But_Cannot_Extend_Itself()
    {
        var (workspaceId, _, keyClient) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var templateId = await PostgresApi.CreateTemplateAsync(keyClient);
        var session = await CreateSessionAsync(keyClient, new { expiresInMinutes = 30 });
        var client = SessionClient(session.GetProperty("token").GetString()!);

        var info = await client.GetFromJsonAsync<JsonElement>("/api/v1/editor/session");
        Assert.Equal("workspace", info.GetProperty("kind").GetString());
        Assert.Equal(workspaceId, info.GetProperty("workspaceId").GetGuid());

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/api-keys")).StatusCode);

        // No puede crear otra sesión de workspace (alargaría una sesión robada)...
        var renewed = await client.PostAsJsonAsync("/api/v1/editor-sessions", new { expiresInMinutes = 480 });
        Assert.Equal(HttpStatusCode.Forbidden, renewed.StatusCode);

        // ...pero sí una de plantilla, que no dura más que ella.
        var child = await CreateSessionAsync(client, new { templateId, expiresInMinutes = 480 });
        Assert.True(child.GetProperty("expiresAt").GetDateTime() <= session.GetProperty("expiresAt").GetDateTime());
    }

    [PostgresFact]
    public async Task Template_Session_Only_Edits_Its_Template()
    {
        var (_, _, keyClient) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var templateId = await PostgresApi.CreateTemplateAsync(keyClient);
        var otherId = await PostgresApi.CreateTemplateAsync(keyClient);
        var session = await CreateSessionAsync(keyClient, new { templateId });
        var token = session.GetProperty("token").GetString()!;

        Assert.EndsWith($"/editor/templates/{templateId}#token={token}", session.GetProperty("editorUrl").GetString());

        var client = SessionClient(token);
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/templates/{templateId}");

        // La plantilla incluida trae datos de prueba (Templates/SampleData).
        Assert.Equal(32, detail.GetProperty("sampleData").GetProperty("conceptos").GetArrayLength());

        // Puede guardar una versión nueva y pedir vista previa.
        var saved = await client.PutAsJsonAsync($"/api/v1/templates/{templateId}", new
        {
            definition = detail.GetProperty("definition"),
            comment = "desde el editor embebido"
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(2, (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("currentVersion").GetInt32());

        var preview = await client.PostAsJsonAsync("/api/v1/preview", new
        {
            definition = detail.GetProperty("definition"),
            data = detail.GetProperty("sampleData")
        });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/templates/{templateId}/versions")).StatusCode);

        // Todo lo demás: 403 con el motivo.
        var other = await client.GetAsync($"/api/v1/templates/{otherId}");
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.Contains("limitada a una plantilla", await other.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/v1/templates/{templateId}/publish", JsonContent.Create(new { }))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/v1/templates/{templateId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/api-keys")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/documents", new { templateId })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/editor-sessions", new { templateId })).StatusCode);
    }

    [PostgresFact]
    public async Task Revoking_The_Key_Ends_Its_Sessions()
    {
        var (_, _, keyClient) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var session = await CreateSessionAsync(keyClient, new { });
        var client = SessionClient(session.GetProperty("token").GetString()!);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/account")).StatusCode);

        var keys = await keyClient.GetFromJsonAsync<JsonElement>("/api/v1/api-keys");
        var keyId = keys.EnumerateArray().Single().GetProperty("id").GetGuid();
        await keyClient.PostAsync($"/api/v1/api-keys/{keyId}/regenerate", null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/account")).StatusCode);
    }

    [PostgresFact]
    public async Task Session_For_Another_Workspace_Template_Is_Not_Found()
    {
        var (_, _, alice) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var (_, _, bob) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var aliceTemplate = await PostgresApi.CreateTemplateAsync(alice);

        var response = await bob.PostAsJsonAsync("/api/v1/editor-sessions", new { templateId = aliceTemplate });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
