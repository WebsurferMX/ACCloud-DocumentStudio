using ACCloud.DocumentStudio.Application.Delivery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace ACCloud.DocumentStudio.Api.Controllers.V1;

/// <summary>Descarga de archivos generados con output=url o en trabajos asíncronos.</summary>
[ApiController]
[Route("api/v1/files")]
// La firma de la URL es la credencial: se puede abrir desde un navegador o compartir.
[AllowAnonymous]
public sealed class FilesController : ControllerBase
{
    private readonly IFileStorage _storage;
    private readonly IFileUrlSigner _signer;
    private readonly TimeProvider _clock;

    public FilesController(IFileStorage storage, IFileUrlSigner signer, TimeProvider clock)
    {
        _storage = storage;
        _signer = signer;
        _clock = clock;
    }

    /// <summary>
    /// Descarga con la URL firmada. 403 si la firma no corresponde, 410 si ya
    /// expiró. Con download=true el navegador lo descarga en lugar de abrirlo.
    /// </summary>
    [HttpGet("{id:guid}")]
    [Produces("application/pdf", "image/png")]
    public async Task<IActionResult> Download(
        Guid id,
        [FromQuery] long expires,
        [FromQuery] string? signature,
        [FromQuery] bool download = false,
        CancellationToken cancellationToken = default)
    {
        if (!_signer.IsValid(id, expires, signature))
        {
            return Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Enlace inválido",
                detail: "La firma del enlace no es válida.");
        }

        var now = _clock.GetUtcNow();

        if (expires <= now.ToUnixTimeSeconds())
        {
            return Expired();
        }

        var file = await _storage.OpenAsync(id, cancellationToken);

        if (file is not { } found)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "No encontrado",
                detail: "El archivo no existe.");
        }

        if (found.Info.ExpiresAt <= now.UtcDateTime)
        {
            await found.Content.DisposeAsync();
            return Expired();
        }

        // Los enlaces son de un solo archivo e inmutables, pero no deben quedar en cachés compartidas.
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";

        var disposition = new ContentDispositionHeaderValue(download ? "attachment" : "inline");
        disposition.SetHttpFileName(found.Info.FileName);
        Response.Headers.ContentDisposition = disposition.ToString();

        return File(found.Content, found.Info.ContentType);
    }

    private ObjectResult Expired() => Problem(
        statusCode: StatusCodes.Status410Gone,
        title: "Enlace expirado",
        detail: "El enlace ya expiró. Vuelve a generar el documento.");
}
