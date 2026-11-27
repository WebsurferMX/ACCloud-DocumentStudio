using ACCloud.DocumentStudio.Application.Delivery;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Api.Services;

/// <summary>URL pública de la API: Storage:PublicBaseUrl o, si falta, la de la petición.</summary>
public sealed class PublicBaseUrl
{
    private readonly string? _configured;

    public PublicBaseUrl(IOptions<StorageOptions> options)
    {
        _configured = string.IsNullOrWhiteSpace(options.Value.PublicBaseUrl)
            ? null
            : options.Value.PublicBaseUrl.TrimEnd('/');
    }

    public string For(HttpRequest request) =>
        _configured ?? $"{request.Scheme}://{request.Host}{request.PathBase}";
}
