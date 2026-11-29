using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Contracts.Documents;
using Microsoft.AspNetCore.Mvc;

namespace ACCloud.DocumentStudio.Api.Controllers.V1;

/// <summary>Estado de los trabajos asíncronos.</summary>
[ApiController]
[Route("api/v1/jobs")]
public sealed class JobsController : ControllerBase
{
    private readonly IDocumentJobService _jobs;
    private readonly PublicBaseUrl _baseUrl;

    public JobsController(IDocumentJobService jobs, PublicBaseUrl baseUrl)
    {
        _jobs = jobs;
        _baseUrl = baseUrl;
    }

    /// <summary>Trabajos recientes del workspace, del más nuevo al más viejo (limit de 1 a 100; por defecto 20).</summary>
    [HttpGet]
    public Task<IReadOnlyList<DocumentJobResponse>> List([FromQuery] int? limit, CancellationToken cancellationToken)
    {
        return _jobs.ListRecentAsync(limit, _baseUrl.For(Request), cancellationToken);
    }

    /// <summary>Estado del trabajo; con Status = Succeeded incluye la URL del archivo.</summary>
    [HttpGet("{id:guid}")]
    public Task<DocumentJobResponse> Get(Guid id, CancellationToken cancellationToken)
    {
        return _jobs.GetAsync(id, _baseUrl.For(Request), cancellationToken);
    }
}
