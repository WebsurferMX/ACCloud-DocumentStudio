namespace ACCloud.DocumentStudio.Application.Accounts;

/// <summary>Sección "Admin" de la configuración.</summary>
public sealed class AdminOptions
{
    public const string SectionName = "Admin";

    /// <summary>
    /// Clave para /api/admin (header X-Admin-Key), mínimo 32 caracteres.
    /// Sin clave, la administración queda deshabilitada.
    /// </summary>
    public string? ApiKey { get; set; }
}
