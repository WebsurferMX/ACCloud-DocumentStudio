using ACCloud.DocumentStudio.Api.Security;
using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application;
using ACCloud.DocumentStudio.Infrastructure;
using ACCloud.DocumentStudio.Infrastructure.Webhooks;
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
    WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = args,
        // Como servicio de Windows el directorio actual es System32: la raíz es la carpeta del ejecutable.
        ContentRootPath = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService()
            ? AppContext.BaseDirectory
            : null
    });

// Solo actúa si lo arranca el administrador de servicios de Windows; en consola no cambia nada.
builder.Host.UseWindowsService(options => options.ServiceName = "ACCloud.DocumentStudio");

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

// Imágenes y fondos por URL: la misma protección contra SSRF que los webhooks
// (no se conecta a IPs internas; se revisa la IP real de cada conexión).
builder.Services.AddHttpClient<
    IImageLoader,
    HttpImageLoader>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(10);
    })
    .ConfigurePrimaryHttpMessageHandler(() => SafeNetworkHandler.Create(
        allowPrivateNetworks: builder.Configuration.GetValue<bool>("Images:AllowPrivateNetworks"),
        allowRedirects: true));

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
