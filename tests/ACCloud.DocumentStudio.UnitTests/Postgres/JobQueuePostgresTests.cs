using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Infrastructure.Storage;
using ACCloud.DocumentStudio.Persistence.Repositories;

namespace ACCloud.DocumentStudio.UnitTests.Postgres;

/// <summary>
/// Cola y archivos en PostgreSQL real. Sin API levantada en esta clase: ningún
/// worker en segundo plano toma los trabajos de la prueba. Los trabajos se crean
/// con fechas del año 2000 para que se tomen antes que cualquier otro de la base.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class JobQueuePostgresTests
{
    private static readonly DateTime Old = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static async Task<List<DocumentJob>> SeedAsync(int count, Action<DocumentJob, int>? configure = null)
    {
        var jobs = Enumerable.Range(0, count)
            .Select(i => DocumentJob.Create(Workspace.DefaultId, null, DocumentJobKind.Render, null, null, """{"baseUrl":"x"}""", Old.AddSeconds(i)))
            .ToList();

        for (var i = 0; i < jobs.Count; i++)
        {
            configure?.Invoke(jobs[i], i);
        }

        await using var context = PostgresTestDatabase.CreateContext();
        context.DocumentJobs.AddRange(jobs);
        await context.SaveChangesAsync();

        return jobs;
    }

    private static async Task<Guid?> ClaimAsync(DateTime now, int maxAttempts = 3)
    {
        await using var context = PostgresTestDatabase.CreateContext();
        return await new DocumentJobRepository(context).ClaimNextAsync(now, now.AddMinutes(10), maxAttempts);
    }

    private static async Task<DocumentJob> LoadAsync(Guid id)
    {
        await using var context = PostgresTestDatabase.CreateContext();
        return (await new DocumentJobRepository(context).GetAsync(id))!;
    }

    [PostgresFact]
    public async Task Concurrent_Workers_Never_Take_The_Same_Job()
    {
        var jobs = await SeedAsync(6);
        var mine = jobs.Select(j => j.Id).ToHashSet();

        // 12 "instancias" a la vez: con SKIP LOCKED cada trabajo lo toma una sola.
        var claims = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => ClaimAsync(DateTime.UtcNow)));
        var claimedMine = claims.Where(id => id is { } value && mine.Contains(value)).Select(id => id!.Value).ToList();

        Assert.Equal(claimedMine.Count, claimedMine.Distinct().Count());
        Assert.Equal(mine.OrderBy(x => x), claimedMine.OrderBy(x => x));

        foreach (var id in mine)
        {
            var job = await LoadAsync(id);
            Assert.Equal(DocumentJobStatus.Running, job.Status);
            Assert.Equal(1, job.Attempts);
            Assert.True(job.LockedUntil > DateTime.UtcNow);
        }
    }

    [PostgresFact]
    public async Task Expired_Lease_Is_Reclaimed_But_A_Live_One_Is_Not()
    {
        var now = DateTime.UtcNow;
        var jobs = await SeedAsync(2, (job, i) => job.MarkRunning(Old, i == 0 ? now.AddMinutes(-1) : now.AddMinutes(30)));

        var claimed = await ClaimAsync(now);

        Assert.Equal(jobs[0].Id, claimed); // el del lease vencido
        Assert.Equal(2, (await LoadAsync(jobs[0].Id)).Attempts);
        Assert.Equal(1, (await LoadAsync(jobs[1].Id)).Attempts); // el vivo no se toca
    }

    [PostgresFact]
    public async Task Repeatedly_Interrupted_Job_Is_Failed_And_Its_Payload_Cleared()
    {
        var now = DateTime.UtcNow;
        var jobs = await SeedAsync(1, (job, _) =>
        {
            job.MarkRunning(Old, Old.AddMinutes(1));
            job.Interrupt(Old.AddMinutes(1));
            job.MarkRunning(Old.AddMinutes(2), Old.AddMinutes(3));
            job.Interrupt(Old.AddMinutes(3));
            job.MarkRunning(Old.AddMinutes(4), Old.AddMinutes(5)); // tercer intento, también interrumpido
        });

        await using (var context = PostgresTestDatabase.CreateContext())
        {
            Assert.True(await new DocumentJobRepository(context).FailAbandonedAsync(now, 3, "abandonado") >= 1);
        }

        var job = await LoadAsync(jobs[0].Id);
        Assert.Equal(DocumentJobStatus.Failed, job.Status);
        Assert.Equal("abandonado", job.Error);
        Assert.Null(job.Payload);
        Assert.NotEqual(jobs[0].Id, await ClaimAsync(now)); // ya no se vuelve a tomar
    }

    [PostgresFact]
    public async Task Files_Are_Stored_Served_And_Expired_In_Postgres()
    {
        var now = DateTime.UtcNow;
        var content = "%PDF-1.7 contenido de prueba"u8.ToArray();

        Guid id;
        await using (var context = PostgresTestDatabase.CreateContext())
        {
            id = (await new PostgresFileStorage(context, TimeProvider.System).SaveAsync(content, "a.pdf", "application/pdf", now.AddMinutes(5))).Id;
        }

        // Otra "instancia" (otro DbContext) lo puede servir.
        await using (var context = PostgresTestDatabase.CreateContext())
        {
            var opened = await new PostgresFileStorage(context, TimeProvider.System).OpenAsync(id);
            Assert.NotNull(opened);
            using var copy = new MemoryStream();
            await opened.Value.Content.CopyToAsync(copy);
            Assert.Equal(content, copy.ToArray());
            Assert.Equal("a.pdf", opened.Value.Info.FileName);
        }

        await using (var context = PostgresTestDatabase.CreateContext())
        {
            var storage = new PostgresFileStorage(context, TimeProvider.System);
            Assert.True(await storage.DeleteExpiredAsync(now.AddMinutes(6)) >= 1);
            Assert.Null(await storage.OpenAsync(id));
        }
    }
}
