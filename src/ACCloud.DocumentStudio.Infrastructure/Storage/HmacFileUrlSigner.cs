using System.Security.Cryptography;
using System.Text;
using ACCloud.DocumentStudio.Application.Delivery;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure.Storage;

/// <summary>
/// Firma HMAC-SHA256 de "{id}.{expires}". Sin la clave no se puede crear ni
/// alargar una URL; cambiar la clave invalida todas las URLs emitidas.
/// </summary>
public sealed class HmacFileUrlSigner : IFileUrlSigner
{
    public const int MinKeyLength = 32;

    private readonly byte[] _key;

    public HmacFileUrlSigner(IOptions<StorageOptions> options, ILogger<HmacFileUrlSigner> logger)
    {
        var configured = options.Value.SigningKey;

        if (string.IsNullOrWhiteSpace(configured))
        {
            logger.LogWarning(
                "Storage:SigningKey no está configurada; se generó una clave temporal. "
                + "Las URLs de descarga dejarán de funcionar al reiniciar la API.");

            _key = RandomNumberGenerator.GetBytes(32);
        }
        else if (configured.Length < MinKeyLength)
        {
            throw new InvalidOperationException($"Storage:SigningKey debe tener al menos {MinKeyLength} caracteres.");
        }
        else
        {
            _key = Encoding.UTF8.GetBytes(configured);
        }
    }

    public string CreateUrl(string baseUrl, Guid fileId, DateTime expiresAt)
    {
        var expires = new DateTimeOffset(DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc)).ToUnixTimeSeconds();

        return $"{baseUrl.TrimEnd('/')}/api/v1/files/{fileId:N}?expires={expires}&signature={Sign(fileId, expires)}";
    }

    public bool IsValid(Guid fileId, long expiresUnixSeconds, string? signature)
    {
        if (string.IsNullOrEmpty(signature))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Sign(fileId, expiresUnixSeconds));
        var actual = Encoding.ASCII.GetBytes(signature);

        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private string Sign(Guid fileId, long expires)
    {
        var payload = Encoding.ASCII.GetBytes($"{fileId:N}.{expires}");
        var hash = HMACSHA256.HashData(_key, payload);

        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
