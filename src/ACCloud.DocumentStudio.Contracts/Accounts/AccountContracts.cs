namespace ACCloud.DocumentStudio.Contracts.Accounts;

/// <summary>GET /api/v1/account y respuestas de administración.</summary>
public sealed class WorkspaceResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>Active | Suspended</summary>
    public string Status { get; init; } = string.Empty;

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }
}

public sealed class ApiKeyResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>Inicio de la key, para reconocerla (dsk_xxxxxxxxxxxx_…).</summary>
    public string Display { get; init; } = string.Empty;

    public DateTime CreatedAt { get; init; }

    public DateTime? LastUsedAt { get; init; }

    public DateTime? RevokedAt { get; init; }
}

/// <summary>La key completa solo se devuelve aquí, al crearla o regenerarla.</summary>
public sealed class CreatedApiKeyResponse
{
    public ApiKeyResponse ApiKey { get; init; } = new();

    public string Key { get; init; } = string.Empty;
}

public sealed class CreateApiKeyRequest
{
    public string Name { get; set; } = string.Empty;
}

public sealed class CreateWorkspaceRequest
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Nombre de la primera API key; por defecto "Principal".</summary>
    public string? ApiKeyName { get; set; }
}

public sealed class UpdateWorkspaceRequest
{
    public string? Name { get; set; }

    /// <summary>Active | Suspended</summary>
    public string? Status { get; set; }
}

public sealed class CreatedWorkspaceResponse
{
    public WorkspaceResponse Workspace { get; init; } = new();

    public CreatedApiKeyResponse ApiKey { get; init; } = new();
}

public sealed class CreateEditorSessionRequest
{
    /// <summary>Con plantilla: sesión limitada a ella (editor embebido). Sin plantilla: todo el workspace (dashboard).</summary>
    public Guid? TemplateId { get; set; }

    /// <summary>Duración en minutos; por defecto 60, máximo Editor:MaxSessionMinutes (480).</summary>
    public int? ExpiresInMinutes { get; set; }
}

public sealed class EditorSessionResponse
{
    /// <summary>Token dse_…; se usa como Authorization: Bearer.</summary>
    public string Token { get; init; } = string.Empty;

    /// <summary>workspace | template</summary>
    public string Scope { get; init; } = string.Empty;

    public Guid? TemplateId { get; init; }

    public DateTime ExpiresAt { get; init; }

    /// <summary>URL lista para abrir o incrustar en un iframe (el token va en el fragmento).</summary>
    public string EditorUrl { get; init; } = string.Empty;
}

/// <summary>GET /api/v1/editor/session: con qué credencial se está trabajando.</summary>
public sealed class SessionInfoResponse
{
    /// <summary>apiKey | workspace | template</summary>
    public string Kind { get; init; } = string.Empty;

    public Guid? TemplateId { get; init; }

    public DateTime? ExpiresAt { get; init; }

    public Guid WorkspaceId { get; init; }

    public string WorkspaceName { get; init; } = string.Empty;
}
