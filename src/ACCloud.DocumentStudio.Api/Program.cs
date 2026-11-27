using ACCloud.DocumentStudio.Api.Security;
using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application;
using ACCloud.DocumentStudio.Infrastructure;
using ACCloud.DocumentStudio.Persistence;
using ACCloud.DocumentStudio.Renderer.Interfaces;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.Renderer.Services;
using ACCloud.DocumentStudio.TemplateEngine.Interfaces;
using ACCloud.DocumentStudio.TemplateEngine.Services;
using Microsoft.OpenApi;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License =
    LicenseType.Community;

var builder =
    WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        // Permite que "type" no sea la primera propiedad de cada elemento.
        options.JsonSerializerOptions.AllowOutOfOrderMetadataProperties = true;
    });

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<ValidationExceptionHandler>();

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition(AuthConstants.ApiKeyScheme, new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Name = AuthConstants.ApiKeyHeader,
        Description = "API key del workspace (dsk_…)."
    });

    options.AddSecurityDefinition(AuthConstants.AdminScheme, new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Name = AuthConstants.AdminKeyHeader,
        Description = "Solo para /api/admin."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference(AuthConstants.ApiKeyScheme, document)] = []
    });
});

builder.Services.AddSingleton<
    ITemplateResolver,
    TemplateResolver>();

builder.Services.AddSingleton<
    ITemplateCompiler,
    TemplateCompiler>();

builder.Services.AddHttpClient<
    IImageLoader,
    HttpImageLoader>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(10);
    });

builder.Services.AddScoped<
    IDocumentRenderer,
    QuestPdfRenderer>();

builder.Services.AddSingleton<
    IPdfOperations,
    QuestPdfOperations>();

builder.Services.AddSingleton<BuiltInTemplateProvider>();

builder.Services.AddSingleton<PublicBaseUrl>();

builder.Services.AddDocumentStudioApplication();

builder.Services.AddDocumentStudioPersistence();

builder.Services.AddDocumentStudioInfrastructure(builder.Configuration);

builder.Services.AddDocumentStudioSecurity(builder.Configuration);

var app = builder.Build();

// Solo en desarrollo: aplica migraciones pendientes al arrancar.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await DatabaseMigrator.MigrateAsync(app.Services, app.Logger);
}

app.UseExceptionHandler();

app.UseSwagger();

app.UseSwaggerUI();

app.UseDocumentStudioEditor();

app.UseAuthentication();

app.UseRateLimiter();

app.UseAuthorization();

app.MapControllers();

app.Run();

/// <summary>Expuesto para pruebas con WebApplicationFactory.</summary>
public partial class Program;
