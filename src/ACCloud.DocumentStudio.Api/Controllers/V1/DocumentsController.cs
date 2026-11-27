using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Contracts.Documents;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Api.Controllers.V1;

/// <summary>Generación de documentos con plantillas guardadas.</summary>
[ApiController]
[Route("api/v1/documents")]
public sealed class DocumentsController : ControllerBase
{
    private readonly IDocumentService _documents;
    private readonly IDocumentDelivery _delivery;
    private readonly IDocumentJobService _jobs;
    private readonly PublicBaseUrl _baseUrl;
    private readonly StorageOptions _storage;

    public DocumentsController(
        IDocumentService documents,
        IDocumentDelivery delivery,
        IDocumentJobService jobs,
        PublicBaseUrl baseUrl,
        IOptions<StorageOptions> storage)
    {
        _documents = documents;
        _delivery = delivery;
        _jobs = jobs;
        _baseUrl = baseUrl;
        _storage = storage.Value;
    }

    /// <summary>
    /// Genera un PDF (o PNG de una página) con la plantilla indicada.
    /// Si no se envía data se usan los datos de prueba de la versión.
    /// Con output=url responde JSON con una URL firmada que expira.
    /// </summary>
    [HttpPost]
    [Produces("application/pdf", "image/png", "application/json")]
    [ProducesResponseType<DocumentUrlResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> Create(
        [FromBody] CreateDocumentRequest request,
        CancellationToken cancellationToken)
    {
        var asUrl = DocumentOutputValidator.ValidateDelivery(request, _storage.MaxExpirationMinutes, isAsync: false);
        var document = await _documents.RenderAsync(request, cancellationToken);

        return await DeliverAsync(document, asUrl, request.Expiration, cancellationToken);
    }

    /// <summary>Une plantillas guardadas y PDFs (base64) en un solo PDF, en el orden recibido.</summary>
    [HttpPost("merge")]
    [Produces("application/pdf", "application/json")]
    [ProducesResponseType<DocumentUrlResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> Merge(
        [FromBody] MergeDocumentsRequest request,
        CancellationToken cancellationToken)
    {
        var asUrl = DocumentOutputValidator.ValidateDelivery(request, _storage.MaxExpirationMinutes, isAsync: false);
        var document = await _documents.MergeAsync(request, cancellationToken);

        return await DeliverAsync(document, asUrl, request.Expiration, cancellationToken);
    }

    /// <summary>
    /// Encola la generación y responde 202 de inmediato. El resultado es siempre
    /// una URL firmada; se consulta en GET /api/v1/jobs/{id} o llega al webhookUrl.
    /// </summary>
    [HttpPost("async")]
    [ProducesResponseType<DocumentJobResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateDocumentRequest request,
        CancellationToken cancellationToken)
    {
        var job = await _jobs.EnqueueAsync(request, _baseUrl.For(Request), cancellationToken);

        return AcceptedAtAction(nameof(JobsController.Get), "Jobs", new { id = job.Id }, job);
    }

    /// <summary>Versión asíncrona de /merge.</summary>
    [HttpPost("merge/async")]
    [ProducesResponseType<DocumentJobResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> MergeAsync(
        [FromBody] MergeDocumentsRequest request,
        CancellationToken cancellationToken)
    {
        var job = await _jobs.EnqueueAsync(request, _baseUrl.For(Request), cancellationToken);

        return AcceptedAtAction(nameof(JobsController.Get), "Jobs", new { id = job.Id }, job);
    }

    private async Task<IActionResult> DeliverAsync(
        RenderedDocument document,
        bool asUrl,
        int? expiration,
        CancellationToken cancellationToken)
    {
        if (asUrl)
        {
            return Ok(await _delivery.StoreAsync(document, expiration, _baseUrl.For(Request), cancellationToken));
        }

        if (document.TotalPages is { } pages)
        {
            Response.Headers["X-Total-Pages"] = pages.ToString();
        }

        return File(document.Content, document.ContentType, document.FileName);
    }
}
