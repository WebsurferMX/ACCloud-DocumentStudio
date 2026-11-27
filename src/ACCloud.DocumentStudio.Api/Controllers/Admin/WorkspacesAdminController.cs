using ACCloud.DocumentStudio.Api.Security;
using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Contracts.Accounts;
using ACCloud.DocumentStudio.Contracts.Templates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ACCloud.DocumentStudio.Api.Controllers.Admin;

/// <summary>Administración de la plataforma. Requiere el header X-Admin-Key.</summary>
[ApiController]
[Route("api/admin/workspaces")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
public sealed class WorkspacesAdminController : ControllerBase
{
    private readonly IAdminService _admin;

    public WorkspacesAdminController(IAdminService admin)
    {
        _admin = admin;
    }

    /// <summary>Crea el workspace y su primera API key (la key completa solo aparece aquí).</summary>
    [HttpPost]
    [ProducesResponseType<CreatedWorkspaceResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateWorkspaceRequest request, CancellationToken cancellationToken)
    {
        var created = await _admin.CreateWorkspaceAsync(request, cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = created.Workspace.Id }, created);
    }

    [HttpGet]
    public Task<PagedResponse<WorkspaceResponse>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
        => _admin.ListWorkspacesAsync(page, pageSize, cancellationToken);

    [HttpGet("{id:guid}")]
    public Task<WorkspaceResponse> Get(Guid id, CancellationToken cancellationToken)
        => _admin.GetWorkspaceAsync(id, cancellationToken);

    /// <summary>Renombra o suspende/reactiva (status: Active | Suspended).</summary>
    [HttpPut("{id:guid}")]
    public Task<WorkspaceResponse> Update(Guid id, [FromBody] UpdateWorkspaceRequest request, CancellationToken cancellationToken)
        => _admin.UpdateWorkspaceAsync(id, request, cancellationToken);

    [HttpGet("{id:guid}/api-keys")]
    public Task<IReadOnlyList<ApiKeyResponse>> ListKeys(Guid id, CancellationToken cancellationToken)
        => _admin.ListKeysAsync(id, cancellationToken);

    /// <summary>Emite una key nueva (por ejemplo, si el workspace perdió las suyas).</summary>
    [HttpPost("{id:guid}/api-keys")]
    [ProducesResponseType<CreatedApiKeyResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateKey(Guid id, [FromBody] CreateApiKeyRequest request, CancellationToken cancellationToken)
    {
        var created = await _admin.CreateKeyAsync(id, request, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, created);
    }
}
