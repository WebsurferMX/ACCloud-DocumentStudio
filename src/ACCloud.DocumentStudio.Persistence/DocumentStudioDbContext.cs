using System.Text;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ACCloud.DocumentStudio.Persistence;

public sealed class DocumentStudioDbContext : DbContext
{
    public const string Schema = "document_studio";

    private readonly IWorkspaceContext? _workspace;

    /// <summary>Sin filtro de workspace (migraciones, pruebas y tareas internas).</summary>
    public DocumentStudioDbContext(DbContextOptions<DocumentStudioDbContext> options)
        : base(options)
    {
    }

    [ActivatorUtilitiesConstructor]
    public DocumentStudioDbContext(DbContextOptions<DocumentStudioDbContext> options, IWorkspaceContext workspace)
        : base(options)
    {
        _workspace = workspace;
    }

    /// <summary>
    /// Workspace actual; EF lo lee en cada consulta (no al crear el modelo).
    /// null = sin filtro.
    /// </summary>
    public Guid? WorkspaceFilter => _workspace?.WorkspaceId;

    public DbSet<Template> Templates => Set<Template>();

    public DbSet<TemplateVersion> TemplateVersions => Set<TemplateVersion>();

    public DbSet<DocumentJob> DocumentJobs => Set<DocumentJob>();

    public DbSet<GeneratedFileRecord> GeneratedFiles => Set<GeneratedFileRecord>();

    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Template>(entity =>
        {
            entity.ToTable("templates");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).ValueGeneratedNever();
            entity.Property(t => t.Name).HasMaxLength(Template.MaxNameLength).IsRequired();
            entity.Property(t => t.Description).HasMaxLength(Template.MaxDescriptionLength);
            entity.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
            entity.Ignore(t => t.IsArchived);
            entity.HasIndex(t => t.Status);
            entity.HasIndex(t => t.WorkspaceId);
            entity.HasOne<Workspace>().WithMany().HasForeignKey(t => t.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(t => WorkspaceFilter == null || t.WorkspaceId == WorkspaceFilter);

            entity.HasMany(t => t.Versions)
                .WithOne()
                .HasForeignKey(v => v.TemplateId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.Navigation(t => t.Versions).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<TemplateVersion>(entity =>
        {
            entity.ToTable("template_versions");
            entity.HasKey(v => v.Id);
            entity.Property(v => v.Id).ValueGeneratedNever();
            entity.Property(v => v.DefinitionJson).HasColumnType("jsonb").IsRequired();
            entity.Property(v => v.SampleDataJson).HasColumnType("jsonb");
            entity.Property(v => v.Comment).HasMaxLength(Template.MaxCommentLength);

            // Dos guardados simultáneos no pueden crear el mismo número de versión.
            entity.HasIndex(v => new { v.TemplateId, v.VersionNumber }).IsUnique();

            entity.HasQueryFilter(v => WorkspaceFilter == null
                || Templates.Any(t => t.Id == v.TemplateId && t.WorkspaceId == WorkspaceFilter));
        });

        modelBuilder.Entity<DocumentJob>(entity =>
        {
            entity.ToTable("document_jobs");
            entity.HasKey(j => j.Id);
            entity.Property(j => j.Id).ValueGeneratedNever();
            entity.Property(j => j.Kind).HasConversion<string>().HasMaxLength(20);
            entity.Property(j => j.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(j => j.WebhookStatus).HasConversion<string>().HasMaxLength(20);
            entity.Property(j => j.Error).HasMaxLength(DocumentJob.MaxErrorLength);
            entity.Property(j => j.WebhookLastError).HasMaxLength(DocumentJob.MaxErrorLength);
            entity.Property(j => j.WebhookUrl).HasMaxLength(DocumentJob.MaxWebhookUrlLength);
            entity.Property(j => j.FileName).HasMaxLength(DocumentJob.MaxFileNameLength);
            entity.Property(j => j.ContentType).HasMaxLength(100);
            entity.Ignore(j => j.IsFinished);
            entity.Property(j => j.Payload).HasColumnType("jsonb");

            // La cola toma los pendientes por fecha de creación.
            entity.HasIndex(j => new { j.Status, j.CreatedAt });

            // Para encontrar rápido los trabajos sin terminar al arrancar.
            entity.HasIndex(j => j.Status);
            entity.HasIndex(j => new { j.WorkspaceId, j.CreatedAt });
            entity.HasOne<Workspace>().WithMany().HasForeignKey(j => j.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(j => WorkspaceFilter == null || j.WorkspaceId == WorkspaceFilter);
        });

        modelBuilder.Entity<GeneratedFileRecord>(entity =>
        {
            entity.ToTable("generated_files");
            entity.HasKey(f => f.Id);
            entity.Property(f => f.Id).ValueGeneratedNever();
            entity.Property(f => f.FileName).HasMaxLength(200).IsRequired();
            entity.Property(f => f.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(f => f.Content).IsRequired();

            // Limpieza de vencidos.
            entity.HasIndex(f => f.ExpiresAt);
        });

        modelBuilder.Entity<Workspace>(entity =>
        {
            entity.ToTable("workspaces");
            entity.HasKey(w => w.Id);
            entity.Property(w => w.Id).ValueGeneratedNever();
            entity.Property(w => w.Name).HasMaxLength(Workspace.MaxNameLength).IsRequired();
            entity.Property(w => w.Status).HasConversion<string>().HasMaxLength(20);
            entity.Ignore(w => w.IsActive);
        });

        modelBuilder.Entity<ApiKey>(entity =>
        {
            entity.ToTable("api_keys");
            entity.HasKey(k => k.Id);
            entity.Property(k => k.Id).ValueGeneratedNever();
            entity.Property(k => k.Name).HasMaxLength(ApiKey.MaxNameLength).IsRequired();
            entity.Property(k => k.Prefix).HasMaxLength(ApiKey.PrefixLength).IsRequired();
            entity.Property(k => k.SecretHash).IsRequired();
            entity.Ignore(k => k.IsRevoked);
            entity.HasIndex(k => k.Prefix).IsUnique();
            entity.HasIndex(k => k.WorkspaceId);
            entity.HasOne<Workspace>().WithMany().HasForeignKey(k => k.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        });

        ApplySnakeCase(modelBuilder);
    }

    /// <summary>Columnas, llaves e índices en snake_case (convención de PostgreSQL).</summary>
    private static void ApplySnakeCase(ModelBuilder modelBuilder)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
            }

            foreach (var key in entity.GetKeys())
            {
                key.SetName(ToSnakeCase(key.GetName()!));
            }

            foreach (var foreignKey in entity.GetForeignKeys())
            {
                foreignKey.SetConstraintName(ToSnakeCase(foreignKey.GetConstraintName()!));
            }

            foreach (var index in entity.GetIndexes())
            {
                index.SetDatabaseName(ToSnakeCase(index.GetDatabaseName()!));
            }
        }
    }

    internal static string ToSnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 8);

        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];

            if (char.IsUpper(c))
            {
                if (i > 0 && name[i - 1] != '_' && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}
