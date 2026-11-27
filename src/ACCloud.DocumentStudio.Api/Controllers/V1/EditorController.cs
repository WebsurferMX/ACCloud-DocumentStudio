using System.Text.Json;
using ACCloud.DocumentStudio.Api.Security;
using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Contracts.Accounts;
using ACCloud.DocumentStudio.Contracts.Editor;
using Microsoft.AspNetCore.Mvc;

namespace ACCloud.DocumentStudio.Api.Controllers.V1;

/// <summary>Sesiones del editor visual y vista previa en vivo.</summary>
[ApiController]
[Route("api/v1")]
public sealed class EditorController : ControllerBase
{
    private static readonly JsonElement EmptyData = JsonDocument.Parse("{}").RootElement.Clone();

    private readonly IEditorSessionService _sessions;
    private readonly IDocumentGenerator _generator;
    private readonly PublicBaseUrl _baseUrl;

    public EditorController(IEditorSessionService sessions, IDocumentGenerator generator, PublicBaseUrl baseUrl)
    {
        _sessions = sessions;
        _generator = generator;
        _baseUrl = baseUrl;
    }

    /// <summary>
    /// Cambia la API key por un token de sesión de corta duración para el editor.
    /// Con templateId la sesión solo puede editar esa plantilla (para incrustar el
    /// editor en otra app); sin templateId, todo el workspace (dashboard).
    /// </summary>
    [HttpPost("editor-sessions")]
    [ProducesResponseType<EditorSessionResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateSession([FromBody] CreateEditorSessionRequest request, CancellationToken cancellationToken)
    {
        var session = await _sessions.CreateAsync(
            request,
            ApiKeyAuthenticationHandler.Caller(User),
            _baseUrl.For(Request),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, session);
    }

    /// <summary>Credencial con la que se está trabajando (el editor lo usa al cargar).</summary>
    [HttpGet("editor/session")]
    public Task<SessionInfoResponse> Session(CancellationToken cancellationToken)
        => _sessions.DescribeAsync(ApiKeyAuthenticationHandler.Caller(User), cancellationToken);

    /// <summary>
    /// Genera la plantilla enviada (sin guardarla). png: una página, con el total
    /// en X-Total-Pages. pdf: el documento completo. Los errores de la plantilla
    /// o de las expresiones responden 400 con el detalle.
    /// </summary>
    [HttpPost("preview")]
    [Produces("image/png", "application/pdf")]
    public async Task<IActionResult> Preview([FromBody] PreviewRequest request, CancellationToken cancellationToken)
    {
        var data = request.Data is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } value ? value : EmptyData;

        var document = await _generator.GenerateAsync(
            request.Definition,
            data,
            request.Format,
            "vista-previa",
            request.Page,
            request.Dpi,
            cancellationToken);

        if (document.TotalPages is { } pages)
        {
            Response.Headers["X-Total-Pages"] = pages.ToString();
        }

        Response.Headers.CacheControl = "no-store";

        return File(document.Content, document.ContentType);
    }
}
