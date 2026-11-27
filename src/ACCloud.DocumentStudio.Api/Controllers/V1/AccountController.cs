using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Contracts.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace ACCloud.DocumentStudio.Api.Controllers.V1;

/// <summary>El workspace de la API key y sus API keys.</summary>
[ApiController]
[Route("api/v1")]
public sealed class AccountController : ControllerBase
{
    private readonly IAccountService _account;

    public AccountController(IAccountService account)
    {
        _account = account;
    }

    /// <summary>Workspace al que pertenece la API key.</summary>
    [HttpGet("account")]
    public Task<WorkspaceResponse> Get(CancellationToken cancellationToken)
        => _account.GetAsync(cancellationToken);

    [HttpGet("api-keys")]
    public Task<IReadOnlyList<ApiKeyResponse>> ListKeys(CancellationToken cancellationToken)
        => _account.ListKeysAsync(cancellationToken);

    /// <summary>Crea una API key. La key completa solo aparece en esta respuesta.</summary>
    [HttpPost("api-keys")]
    [ProducesResponseType<CreatedApiKeyResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateKey([FromBody] CreateApiKeyRequest request, CancellationToken cancellationToken)
    {
        var created = await _account.CreateKeyAsync(request, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>Revoca la key de inmediato. No se puede revocar la única activa (409).</summary>
    [HttpDelete("api-keys/{id:guid}")]
    public async Task<IActionResult> RevokeKey(Guid id, CancellationToken cancellationToken)
    {
        await _account.RevokeKeyAsync(id, cancellationToken);

        return NoContent();
    }

    /// <summary>Revoca la key y emite otra con el mismo nombre.</summary>
    [HttpPost("api-keys/{id:guid}/regenerate")]
    public Task<CreatedApiKeyResponse> RegenerateKey(Guid id, CancellationToken cancellationToken)
        => _account.RegenerateKeyAsync(id, cancellationToken);
}
