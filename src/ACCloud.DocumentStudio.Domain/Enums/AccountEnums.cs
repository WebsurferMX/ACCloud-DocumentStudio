namespace ACCloud.DocumentStudio.Domain.Enums;

public enum WorkspaceStatus
{
    Active = 1,

    /// <summary>Sus API keys se rechazan con 403.</summary>
    Suspended = 2
}
