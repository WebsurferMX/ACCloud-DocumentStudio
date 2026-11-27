using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ACCloud.DocumentStudio.Application.Exceptions;
using ACCloud.DocumentStudio.Contracts.Accounts;
using ACCloud.DocumentStudio.Domain.Interfaces;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Application.Accounts;

/// <summary>Cómo se autenticó la petición.</summary>
public enum CredentialKind
{
    /// <summary>API key del workspace (dsk_…).</summary>
    ApiKey = 1,

    /// <summary>Sesión de editor con acceso a todo el workspace (dashboard).</summary>
    WorkspaceSession = 2,

    /// <summary>Sesión de editor limitada a una plantilla (editor embebido).</summary>
    TemplateSession = 3
}

/// <summary>Sección "Editor" de la configuración.</summary>
public sealed class EditorOptions
{
    public const string SectionName = "Editor";

    /// <summary>
    /// Clave para firmar los tokens de sesión (mínimo 32 caracteres). Si falta,
    /// se genera una al arrancar y las sesiones abiertas se pierden al reiniciar.
    /// </summary>
    public string? SigningKey { get; set; }

    public int DefaultSessionMinutes { get; set; } = 60;

    /// <summary>Por defecto 8 horas.</summary>
    public int MaxSessionMinutes { get; set; } = 480;

    /// <summary>
    /// Orígenes que pueden incrustar el editor en un iframe (CSP frame-ancestors),
    /// por ejemplo "https://app.cliente.com". Vacío = solo el mismo origen.
    /// </summary>
    public string[] AllowedFrameAncestors { get; set; } = [];
}

/// <summary>Contenido firmado de un token de sesión.</summary>
public sealed record EditorSessionClaims(
    [property: JsonPropertyName("w")] Guid WorkspaceId,
    [property: JsonPropertyName("k")] Guid ApiKeyId,
    [property: JsonPropertyName("t")] Guid? TemplateId,
    [property: JsonPropertyName("e")] long ExpiresUnix,
    [property: JsonPropertyName("n")] string Nonce);

/// <summary>
/// Token <c>dse_{payload}.{firma}</c>: JSON en base64url firmado con HMAC-SHA256.
/// No se guarda en la base; vence solo. Revocar la API key que lo creó, o
/// suspender el workspace, lo invalida en la siguiente petición.
/// </summary>
public sealed class EditorSessionTokens
{
    public const string Scheme = "dse_";
    public const int MinKeyLength = 32;

    private readonly byte[] _key;
    private readonly TimeProvider _clock;

    public EditorSessionTokens(IOptions<EditorOptions> options, TimeProvider clock, ILogger<EditorSessionTokens> logger)
    {
        _clock = clock;

        var configured = options.Value.SigningKey;

        if (string.IsNullOrWhiteSpace(configured))
        {
            logger.LogWarning(
                "Editor:SigningKey no está configurada; se generó una clave temporal. "
                + "Las sesiones del editor se perderán al reiniciar la API.");

            _key = RandomNumberGenerator.GetBytes(32);
        }
        else if (configured.Length < MinKeyLength)
        {
            throw new InvalidOperationException($"Editor:SigningKey debe tener al menos {MinKeyLength} caracteres.");
        }
        else
        {
            _key = Encoding.UTF8.GetBytes(configured);
        }
    }

    public string Create(EditorSessionClaims claims)
    {
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(claims));

        return $"{Scheme}{payload}.{Sign(payload)}";
    }

    /// <summary>Claims si la firma es correcta y no ha vencido; si no, null.</summary>
    public EditorSessionClaims? Validate(string? token)
    {
        if (token is null || !token.StartsWith(Scheme, StringComparison.Ordinal) || token.Length > 1024)
        {
            return null;
        }

        var body = token[Scheme.Length..];
        var dot = body.IndexOf('.');

        if (dot <= 0)
        {
            return null;
        }

        var payload = body[..dot];
        var signature = body[(dot + 1)..];

        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(payload)), Encoding.ASCII.GetBytes(signature)))
        {
            return null;
        }

        try
        {
            var claims = JsonSerializer.Deserialize<EditorSessionClaims>(FromBase64Url(payload));

            return claims is not null && claims.ExpiresUnix > _clock.GetUtcNow().ToUnixTimeSeconds() ? claims : null;
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return null;
        }
    }

    private string Sign(string payload) => Base64Url(HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(payload)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '='));
    }
}

public interface IEditorSessionService
{
    /// <summary>Crea una sesión para quien llama (ver reglas en la implementación).</summary>
    Task<EditorSessionResponse> CreateAsync(
        CreateEditorSessionRequest request,
        CallerIdentity caller,
        string baseUrl,
        CancellationToken cancellationToken = default);

    Task<SessionInfoResponse> DescribeAsync(CallerIdentity caller, CancellationToken cancellationToken = default);
}

/// <summary>Quién hace la petición, tal como lo dejó la autenticación.</summary>
public sealed record CallerIdentity(
    CredentialKind Kind,
    Guid WorkspaceId,
    Guid ApiKeyId,
    Guid? TemplateId,
    DateTime? ExpiresAt);

public sealed class EditorSessionService : IEditorSessionService
{
    private readonly EditorSessionTokens _tokens;
    private readonly ITemplateRepository _templates;
    private readonly IWorkspaceRepository _workspaces;
    private readonly TimeProvider _clock;
    private readonly EditorOptions _options;

    public EditorSessionService(
        EditorSessionTokens tokens,
        ITemplateRepository templates,
        IWorkspaceRepository workspaces,
        TimeProvider clock,
        IOptions<EditorOptions> options)
    {
        _tokens = tokens;
        _templates = templates;
        _workspaces = workspaces;
        _clock = clock;
        _options = options.Value;
    }

    /// <summary>
    /// Reglas: con API key, cualquier sesión. Con una sesión de workspace, solo
    /// sesiones de plantilla que no duren más que ella (no se puede alargar una
    /// sesión robada). Una sesión de plantilla no puede crear sesiones.
    /// </summary>
    public async Task<EditorSessionResponse> CreateAsync(
        CreateEditorSessionRequest request,
        CallerIdentity caller,
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        if (caller.Kind == CredentialKind.TemplateSession
            || (caller.Kind == CredentialKind.WorkspaceSession && request.TemplateId is null))
        {
            throw new SessionNotAllowedException(
                "Esta sesión no puede crear sesiones de workspace. Usa una API key, o pide una sesión para una plantilla.");
        }

        var minutes = request.ExpiresInMinutes ?? _options.DefaultSessionMinutes;
        var max = Math.Max(1, _options.MaxSessionMinutes);

        if (minutes < 1 || minutes > max)
        {
            throw new DocumentValidationException($"expiresInMinutes debe estar entre 1 y {max}.");
        }

        var now = _clock.GetUtcNow();
        var expires = now.AddMinutes(minutes);

        if (caller.ExpiresAt is { } callerExpires && expires.UtcDateTime > callerExpires)
        {
            expires = new DateTimeOffset(callerExpires, TimeSpan.Zero);
        }

        if (request.TemplateId is { } templateId)
        {
            // El filtro de workspace hace que una plantilla ajena responda 404.
            var template = await _templates.GetAsync(templateId, cancellationToken);

            if (template is null || template.IsArchived)
            {
                throw NotFoundException.Template(templateId);
            }
        }

        var token = _tokens.Create(new EditorSessionClaims(
            caller.WorkspaceId,
            caller.ApiKeyId,
            request.TemplateId,
            expires.ToUnixTimeSeconds(),
            Convert.ToHexString(RandomNumberGenerator.GetBytes(8))));

        var root = baseUrl.TrimEnd('/');

        return new EditorSessionResponse
        {
            Token = token,
            Scope = request.TemplateId is null ? "workspace" : "template",
            TemplateId = request.TemplateId,
            ExpiresAt = DateTimeOffset.FromUnixTimeSeconds(expires.ToUnixTimeSeconds()).UtcDateTime,

            // El token va en el fragmento (#): el navegador no lo manda al servidor ni en el Referer.
            EditorUrl = request.TemplateId is { } id
                ? $"{root}/editor/templates/{id}#token={token}"
                : $"{root}/editor/#token={token}"
        };
    }

    public async Task<SessionInfoResponse> DescribeAsync(CallerIdentity caller, CancellationToken cancellationToken = default)
    {
        var workspace = await _workspaces.GetAsync(caller.WorkspaceId, cancellationToken)
                        ?? throw new NotFoundException("El workspace no existe.");

        return new SessionInfoResponse
        {
            Kind = caller.Kind switch
            {
                CredentialKind.ApiKey => "apiKey",
                CredentialKind.WorkspaceSession => "workspace",
                _ => "template"
            },
            TemplateId = caller.TemplateId,
            ExpiresAt = caller.ExpiresAt,
            WorkspaceId = workspace.Id,
            WorkspaceName = workspace.Name
        };
    }
}

/// <summary>La credencial no permite la operación (HTTP 403).</summary>
public sealed class SessionNotAllowedException : Exception
{
    public SessionNotAllowedException(string message)
        : base(message)
    {
    }
}
