using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using ACCloud.DocumentStudio.Application.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Api.Security;

public static class AuthConstants
{
    public const string ApiKeyScheme = "ApiKey";
    public const string AdminScheme = "AdminKey";

    public const string ApiKeyHeader = "X-API-Key";
    public const string AdminKeyHeader = "X-Admin-Key";

    /// <summary>Política por defecto: API key válida y workspace activo.</summary>
    public const string WorkspacePolicy = "Workspace";
    public const string AdminPolicy = "Admin";

    public const string WorkspaceClaim = "workspace_id";
    public const string ApiKeyClaim = "api_key_id";
    public const string WorkspaceStatusClaim = "workspace_status";
    public const string CredentialClaim = "credential";
    public const string SessionTemplateClaim = "session_template";
    public const string SessionExpiresClaim = "session_expires";

    /// <summary>Mensaje del 403 que deja la autorización en HttpContext.Items.</summary>
    public const string ForbiddenReasonItem = "DocumentStudio.ForbiddenReason";
}

/// <summary>
/// Autentica con <c>X-API-Key: dsk_…</c> o <c>Authorization: Bearer dsk_…</c>
/// y fija el workspace de la petición en <see cref="WorkspaceContext"/>.
/// </summary>
public sealed class ApiKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly IApiKeyAuthenticator _authenticator;
    private readonly WorkspaceContext _workspace;
    private readonly IProblemDetailsService _problems;

    public ApiKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IApiKeyAuthenticator authenticator,
        WorkspaceContext workspace,
        IProblemDetailsService problems)
        : base(options, logger, encoder)
    {
        _authenticator = authenticator;
        _workspace = workspace;
        _problems = problems;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var key = ReadKey(Request);

        if (key is null)
        {
            return AuthenticateResult.NoResult();
        }

        var identity = await _authenticator.AuthenticateAsync(key, Context.RequestAborted);

        if (identity is null)
        {
            return AuthenticateResult.Fail("API key inválida o revocada.");
        }

        _workspace.Set(identity.WorkspaceId, identity.ApiKeyId);

        var claims = new List<Claim>
        {
            new(AuthConstants.WorkspaceClaim, identity.WorkspaceId.ToString()),
            new(AuthConstants.ApiKeyClaim, identity.ApiKeyId.ToString()),
            new(AuthConstants.WorkspaceStatusClaim, identity.WorkspaceActive ? "Active" : "Suspended"),
            new(AuthConstants.CredentialClaim, identity.Kind.ToString())
        };

        if (identity.TemplateId is { } templateId)
        {
            claims.Add(new Claim(AuthConstants.SessionTemplateClaim, templateId.ToString()));
        }

        if (identity.ExpiresAt is { } expires)
        {
            claims.Add(new Claim(AuthConstants.SessionExpiresClaim, expires.ToString("O")));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(
            StatusCodes.Status401Unauthorized,
            "No autenticado",
            ReadKey(Request) is null
                ? $"Falta la API key: envíala en el header {AuthConstants.ApiKeyHeader}."
                : "La API key o la sesión no es válida, venció o fue revocada.");

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(
            StatusCodes.Status403Forbidden,
            "Acceso denegado",
            Context.Items[AuthConstants.ForbiddenReasonItem] as string
            ?? "El workspace está suspendido. Contacta al administrador.");

    /// <summary>Credencial de la petición, a partir de los claims.</summary>
    public static CallerIdentity Caller(ClaimsPrincipal user)
    {
        var kind = Enum.Parse<CredentialKind>(user.FindFirst(AuthConstants.CredentialClaim)!.Value);
        var template = user.FindFirst(AuthConstants.SessionTemplateClaim)?.Value;
        var expires = user.FindFirst(AuthConstants.SessionExpiresClaim)?.Value;

        return new CallerIdentity(
            kind,
            Guid.Parse(user.FindFirst(AuthConstants.WorkspaceClaim)!.Value),
            Guid.Parse(user.FindFirst(AuthConstants.ApiKeyClaim)!.Value),
            template is null ? null : Guid.Parse(template),
            expires is null ? null : DateTime.Parse(expires, null, System.Globalization.DateTimeStyles.RoundtripKind));
    }

    internal static string? ReadKey(HttpRequest request)
    {
        if (request.Headers.TryGetValue(AuthConstants.ApiKeyHeader, out var header) && !string.IsNullOrWhiteSpace(header))
        {
            return header.ToString().Trim();
        }

        var authorization = request.Headers.Authorization.ToString();

        return authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization["Bearer ".Length..].Trim()
            : null;
    }

    private async Task WriteProblemAsync(int status, string title, string detail)
    {
        Response.StatusCode = status;

        if (status == StatusCodes.Status401Unauthorized)
        {
            Response.Headers.WWWAuthenticate = $"{AuthConstants.ApiKeyScheme} header=\"{AuthConstants.ApiKeyHeader}\"";
        }

        await _problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = Context,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail }
        });
    }
}

/// <summary>Autentica /api/admin con <c>X-Admin-Key</c> (Admin:ApiKey).</summary>
public sealed class AdminKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const int MinKeyLength = 32;

    private readonly AdminOptions _admin;
    private readonly IProblemDetailsService _problems;

    public AdminKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IOptions<AdminOptions> admin,
        IProblemDetailsService problems)
        : base(options, logger, encoder)
    {
        _admin = admin.Value;
        _problems = problems;
    }

    private bool Enabled => _admin.ApiKey is { Length: >= MinKeyLength };

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Enabled || !Request.Headers.TryGetValue(AuthConstants.AdminKeyHeader, out var header))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(_admin.ApiKey!));
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(header.ToString()));

        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
        {
            return Task.FromResult(AuthenticateResult.Fail("Clave de administrador inválida."));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "admin")], Scheme.Name));

        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;

        await _problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = Context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "No autenticado",
                Detail = Enabled
                    ? $"Falta o es inválida la clave de administrador ({AuthConstants.AdminKeyHeader})."
                    : $"La administración está deshabilitada: define Admin:ApiKey (mínimo {MinKeyLength} caracteres)."
            }
        });
    }
}
