using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ACCloud.DocumentStudio.Api.Security;

/// <summary>Sección "RateLimiting" de la configuración.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>
    /// Peticiones por minuto por IP sin API key válida (descargas firmadas, 401).
    /// Frena intentos de adivinar keys; las peticiones autenticadas no tienen límite.
    /// </summary>
    public int AnonymousPerMinute { get; set; } = 120;
}

public static class SecuritySetup
{
    public static IServiceCollection AddDocumentStudioSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RateLimitingOptions>(configuration.GetSection(RateLimitingOptions.SectionName));

        services
            .AddAuthentication(AuthConstants.ApiKeyScheme)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(AuthConstants.ApiKeyScheme, null)
            .AddScheme<AuthenticationSchemeOptions, AdminKeyAuthenticationHandler>(AuthConstants.AdminScheme, null);

        var workspacePolicy = new AuthorizationPolicyBuilder(AuthConstants.ApiKeyScheme)
            .RequireAuthenticatedUser()
            .RequireClaim(AuthConstants.WorkspaceStatusClaim, "Active")
            .AddRequirements(new TemplateSessionScopeRequirement())
            .Build();

        services.AddSingleton<IAuthorizationHandler, TemplateSessionScopeHandler>();

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthConstants.WorkspacePolicy, workspacePolicy)
            .AddPolicy(AuthConstants.AdminPolicy, policy => policy
                .AddAuthenticationSchemes(AuthConstants.AdminScheme)
                .RequireRole("admin"))
            // Todo endpoint sin [Authorize]/[AllowAnonymous] propio exige API key.
            .SetFallbackPolicy(workspacePolicy);

        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(Partition);
            options.OnRejected = OnRejectedAsync;
        });

        return services;
    }

    /// <summary>
    /// Sin límite para las peticiones con API key válida (uso ilimitado). Sin key,
    /// una ventana fija de 1 minuto por IP.
    /// </summary>
    private static RateLimitPartition<string> Partition(HttpContext context)
    {
        var workspace = context.User.FindFirst(AuthConstants.WorkspaceClaim)?.Value;

        if (workspace is not null)
        {
            return RateLimitPartition.GetNoLimiter($"ws:{workspace}");
        }

        var anonymous = context.RequestServices
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<RateLimitingOptions>>().Value.AnonymousPerMinute;
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "desconocida";

        return anonymous <= 0
            ? RateLimitPartition.GetNoLimiter($"ip:{ip}")
            : RateLimitPartition.GetFixedWindowLimiter($"ip:{ip}", _ => Window(anonymous));
    }

    private static FixedWindowRateLimiterOptions Window(int permits) => new()
    {
        PermitLimit = permits,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
        AutoReplenishment = true
    };

    private static async ValueTask OnRejectedAsync(OnRejectedContext rejected, CancellationToken cancellationToken)
    {
        var context = rejected.HttpContext;
        var retryAfter = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait)
            ? (int)Math.Ceiling(wait.TotalSeconds)
            : 60;

        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);

        await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Demasiadas peticiones",
                Detail = $"Demasiadas peticiones sin una API key válida desde esta dirección. Intenta de nuevo en {retryAfter} s."
            }
        });
    }
}
