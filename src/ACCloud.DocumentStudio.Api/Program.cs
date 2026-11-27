using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application;
using ACCloud.DocumentStudio.Infrastructure;
using ACCloud.DocumentStudio.Persistence;
using ACCloud.DocumentStudio.Renderer.Interfaces;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.Renderer.Services;
using ACCloud.DocumentStudio.TemplateEngine.Interfaces;
using ACCloud.DocumentStudio.TemplateEngine.Services;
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

builder.Services.AddSwaggerGen();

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

var app = builder.Build();

// Solo en desarrollo: aplica migraciones pendientes al arrancar.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await DatabaseMigrator.MigrateAsync(app.Services, app.Logger);
}

app.UseExceptionHandler();

app.UseSwagger();

app.UseSwaggerUI();

app.MapControllers();

app.Run();

/// <summary>Expuesto para pruebas con WebApplicationFactory.</summary>
public partial class Program;
