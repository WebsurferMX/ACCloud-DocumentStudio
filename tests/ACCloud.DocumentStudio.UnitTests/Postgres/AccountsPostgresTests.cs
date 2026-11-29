using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Persistence.Repositories;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace ACCloud.DocumentStudio.UnitTests.Postgres;

/// <summary>Workspaces, API keys, aislamiento y retención contra PostgreSQL real.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountsPostgresTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AccountsPostgresTests(WebApplicationFactory<Program> factory)
    {
        _factory = PostgresApi.Configure(factory);
    }

    [PostgresFact]
    public async Task Migration_Moved_Existing_Data_To_Default_Workspace()
    {
        await using var context = PostgresTestDatabase.CreateContext();

        var workspace = await context.Workspaces.SingleAsync(w => w.Id == Workspace.DefaultId);

        Assert.Equal(WorkspaceStatus.Active, workspace.Status);
    }

    [PostgresFact]
    public async Task Workspaces_Cannot_See_Each_Others_Templates()
    {
        var (_, _, alice) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var (_, _, bob) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var templateId = await PostgresApi.CreateTemplateAsync(alice);

        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/v1/templates/{templateId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/templates/{templateId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/templates/{templateId}/versions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/templates/{templateId}/versions/1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync("/api/v1/documents", new { templateId })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/v1/templates/{templateId}")).StatusCode);

        var bobList = await bob.GetFromJsonAsync<JsonElement>("/api/v1/templates?pageSize=100");
        Assert.Equal(0, bobList.GetProperty("total").GetInt32());

        var aliceList = await alice.GetFromJsonAsync<JsonElement>("/api/v1/templates?pageSize=100");
        Assert.Equal(1, aliceList.GetProperty("total").GetInt32());
    }

    [PostgresFact]
    public async Task Api_Keys_Can_Be_Created_Revoked_And_Regenerated()
    {
        var (_, firstKey, first) = await PostgresApi.CreateWorkspaceAsync(_factory);

        // No se puede revocar la única key activa.
        var keys = await first.GetFromJsonAsync<JsonElement>("/api/v1/api-keys");
        var firstId = keys.EnumerateArray().Single().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await first.DeleteAsync($"/api/v1/api-keys/{firstId}")).StatusCode);

        // Se crea otra; la lista nunca muestra la key completa.
        var created = await (await first.PostAsJsonAsync("/api/v1/api-keys", new { name = "Servidor" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var secondKey = created.GetProperty("key").GetString()!;
        var secondId = created.GetProperty("apiKey").GetProperty("id").GetGuid();
        var second = PostgresApi.ClientFor(_factory, secondKey);

        var listed = await second.GetStringAsync("/api/v1/api-keys");
        Assert.DoesNotContain(firstKey, listed);
        Assert.DoesNotContain(secondKey, listed);
        Assert.Contains(secondKey[..17], listed);

        // Revocar la primera la invalida de inmediato.
        Assert.Equal(HttpStatusCode.NoContent, (await second.DeleteAsync($"/api/v1/api-keys/{firstId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/v1/account")).StatusCode);

        // Regenerar: la anterior deja de servir y la nueva funciona.
        var regenerated = await (await second.PostAsync($"/api/v1/api-keys/{secondId}/regenerate", null))
            .Content.ReadFromJsonAsync<JsonElement>();
        var third = PostgresApi.ClientFor(_factory, regenerated.GetProperty("key").GetString()!);

        Assert.Equal("Servidor", regenerated.GetProperty("apiKey").GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/v1/account")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await third.GetAsync("/api/v1/account")).StatusCode);
    }

    [PostgresFact]
    public async Task Suspended_Workspace_Gets_403_Until_Reactivated()
    {
        var (workspaceId, _, client) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var admin = PostgresApi.Admin(_factory);

        await admin.PutAsJsonAsync($"/api/admin/workspaces/{workspaceId}", new { status = "Suspended" });
        var suspended = await client.GetAsync("/api/v1/account");

        Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);
        Assert.Contains("suspendido", await suspended.Content.ReadAsStringAsync());

        var updated = await (await admin.PutAsJsonAsync($"/api/admin/workspaces/{workspaceId}", new { status = "Active", name = "Reactivado" }))
            .Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal("Reactivado", updated.GetProperty("name").GetString());
        Assert.Equal("Active", updated.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/account")).StatusCode);
    }

    [PostgresFact]
    public async Task Admin_Validates_Key_And_Name()
    {
        var wrongKey = _factory.CreateClient();
        wrongKey.DefaultRequestHeaders.Add("X-Admin-Key", new string('z', 40));
        Assert.Equal(HttpStatusCode.Unauthorized, (await wrongKey.GetAsync("/api/admin/workspaces")).StatusCode);

        var response = await PostgresApi.Admin(_factory).PostAsJsonAsync("/api/admin/workspaces", new { name = " " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Retention_Deletes_Only_Old_Finished_Jobs()
    {
        var (workspaceId, _, _) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var now = DateTime.UtcNow;

        var old = DocumentJob.Create(workspaceId, null, DocumentJobKind.Render, null, null, "{}", now.AddDays(-40));
        old.MarkRunning(now.AddDays(-40));
        old.MarkFailed("x", now.AddDays(-40));

        var recent = DocumentJob.Create(workspaceId, null, DocumentJobKind.Render, null, null, "{}", now.AddDays(-1));
        recent.MarkRunning(now.AddDays(-1));
        recent.MarkFailed("x", now.AddDays(-1));

        var queued = DocumentJob.Create(workspaceId, null, DocumentJobKind.Render, null, null, "{}", now.AddDays(-40));

        await using (var context = PostgresTestDatabase.CreateContext())
        {
            context.DocumentJobs.AddRange(old, recent, queued);
            await context.SaveChangesAsync();
        }

        await using (var context = PostgresTestDatabase.CreateContext())
        {
            Assert.True(await new DocumentJobRepository(context).DeleteFinishedBeforeAsync(now.AddDays(-30)) >= 1);

            Assert.False(await context.DocumentJobs.AnyAsync(j => j.Id == old.Id));
            Assert.True(await context.DocumentJobs.AnyAsync(j => j.Id == recent.Id));
            Assert.True(await context.DocumentJobs.AnyAsync(j => j.Id == queued.Id));
        }
    }
}
