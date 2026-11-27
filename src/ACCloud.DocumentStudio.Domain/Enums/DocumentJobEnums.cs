namespace ACCloud.DocumentStudio.Domain.Enums;

public enum DocumentJobKind
{
    /// <summary>Un documento con una plantilla.</summary>
    Render = 1,

    /// <summary>Varios documentos unidos en un PDF.</summary>
    Merge = 2
}

public enum DocumentJobStatus
{
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4
}

public enum WebhookStatus
{
    /// <summary>El trabajo no tiene webhook.</summary>
    None = 0,

    /// <summary>Se enviará al terminar el trabajo.</summary>
    Pending = 1,

    Delivered = 2,

    /// <summary>Se agotaron los intentos.</summary>
    Failed = 3
}
