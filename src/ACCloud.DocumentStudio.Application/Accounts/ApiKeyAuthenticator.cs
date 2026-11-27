using System.Security.Cryptography;
using System.Text;
using ACCloud.DocumentStudio.Domain.Interfaces;

namespace ACCloud.DocumentStudio.Application.Accounts;

/// <summary>
/// Formato: <c>dsk_{prefijo de 12}_{secreto de 43}</c>. El secreto son 32 bytes
/// aleatorios (256 bits), así que basta un SHA-256: no se puede adivinar por
/// fuerza bruta y no hace falta un hash lento.
/// </summary>
public static class ApiKeyFormat
{
    public const string Scheme = "dsk_";

    private const string PrefixAlphabet = "abcdefghijkmnpqrstuvwxyz23456789";

    public static (string Key, string Prefix, byte[] Hash) Generate()
    {
        var prefix = RandomNumberGenerator.GetString(PrefixAlphabet, Domain.Entities.ApiKey.PrefixLength);
        var secret = Base64Url(RandomNumberGenerator.GetBytes(32));
        var key = $"{Scheme}{prefix}_{secret}";

        return (key, prefix, Hash(key));
    }

    /// <summary>Prefijo de una key con formato válido; null si no lo tiene.</summary>
    public static string? TryGetPrefix(string? key)
    {
        if (key is null || key.Length != Scheme.Length + Domain.Entities.ApiKey.PrefixLength + 1 + 43
            || !key.StartsWith(Scheme, StringComparison.Ordinal)
            || key[Scheme.Length + Domain.Entities.ApiKey.PrefixLength] != '_')
        {
            return null;
        }

        return key.Substring(Scheme.Length, Domain.Entities.ApiKey.PrefixLength);
    }

    public static byte[] Hash(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));

    public static string Display(string prefix) => $"{Scheme}{prefix}_…";

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Resultado de autenticar una API key o un token de sesión del editor.</summary>
public sealed record ApiKeyIdentity(
    Guid WorkspaceId,
    Guid ApiKeyId,
    bool WorkspaceActive,
    CredentialKind Kind = CredentialKind.ApiKey,
    Guid? TemplateId = null,
    DateTime? ExpiresAt = null);

public interface IApiKeyAuthenticator
{
    /// <summary>
    /// Acepta una API key (dsk_…) o un token de sesión del editor (dse_…).
    /// null si no existe, está revocada, venció o no tiene formato válido.
    /// </summary>
    Task<ApiKeyIdentity?> AuthenticateAsync(string? key, CancellationToken cancellationToken = default);
}

public sealed class ApiKeyAuthenticator : IApiKeyAuthenticator
{
    private readonly IApiKeyRepository _keys;
    private readonly EditorSessionTokens _sessions;
    private readonly TimeProvider _clock;

    public ApiKeyAuthenticator(IApiKeyRepository keys, EditorSessionTokens sessions, TimeProvider clock)
    {
        _keys = keys;
        _sessions = sessions;
        _clock = clock;
    }

    public async Task<ApiKeyIdentity?> AuthenticateAsync(string? key, CancellationToken cancellationToken = default)
    {
        if (key?.StartsWith(EditorSessionTokens.Scheme, StringComparison.Ordinal) == true)
        {
            return await AuthenticateSessionAsync(key, cancellationToken);
        }

        var prefix = ApiKeyFormat.TryGetPrefix(key);

        if (prefix is null)
        {
            return null;
        }

        var found = await _keys.FindByPrefixAsync(prefix, cancellationToken);

        if (found is not { } match
            || match.Key.IsRevoked
            || !CryptographicOperations.FixedTimeEquals(match.Key.SecretHash, ApiKeyFormat.Hash(key!)))
        {
            return null;
        }

        if (match.Key.Touch(_clock.GetUtcNow().UtcDateTime))
        {
            await _keys.SaveChangesAsync(cancellationToken);
        }

        return new ApiKeyIdentity(match.Workspace.Id, match.Key.Id, match.Workspace.IsActive);
    }

    private async Task<ApiKeyIdentity?> AuthenticateSessionAsync(string token, CancellationToken cancellationToken)
    {
        var claims = _sessions.Validate(token);

        if (claims is null)
        {
            return null;
        }

        // La sesión vale mientras la key que la creó siga activa.
        var found = await _keys.FindByIdAsync(claims.ApiKeyId, cancellationToken);

        if (found is not { } match || match.Key.IsRevoked || match.Workspace.Id != claims.WorkspaceId)
        {
            return null;
        }

        return new ApiKeyIdentity(
            match.Workspace.Id,
            match.Key.Id,
            match.Workspace.IsActive,
            claims.TemplateId is null ? CredentialKind.WorkspaceSession : CredentialKind.TemplateSession,
            claims.TemplateId,
            DateTimeOffset.FromUnixTimeSeconds(claims.ExpiresUnix).UtcDateTime);
    }
}
