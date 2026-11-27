using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;

namespace ACCloud.DocumentStudio.Api.Security;

/// <summary>
/// Una sesión limitada a una plantilla (editor embebido) solo puede leer y
/// guardar esa plantilla, ver y restaurar sus versiones, pedir vista previa y
/// consultar su propia sesión. No puede publicar, archivar, generar documentos,
/// ver otras plantillas ni administrar API keys.
/// </summary>
public sealed class TemplateSessionScopeRequirement : IAuthorizationRequirement
{
}

public sealed partial class TemplateSessionScopeHandler : AuthorizationHandler<TemplateSessionScopeRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TemplateSessionScopeRequirement requirement)
    {
        var scope = context.User.FindFirst(AuthConstants.SessionTemplateClaim)?.Value;

        // API keys y sesiones de workspace no tienen esta restricción.
        if (scope is null)
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        if (context.Resource is HttpContext http && IsAllowed(http.Request.Method, http.Request.Path.Value ?? string.Empty, scope))
        {
            context.Succeed(requirement);
        }
        else if (context.Resource is HttpContext denied)
        {
            denied.Items[AuthConstants.ForbiddenReasonItem] =
                "Esta sesión del editor está limitada a una plantilla y no permite esta operación.";
        }

        return Task.CompletedTask;
    }

    internal static bool IsAllowed(string method, string path, string templateId)
    {
        path = path.TrimEnd('/');

        if (HttpMethods.IsGet(method) && path.Equals("/api/v1/editor/session", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (HttpMethods.IsPost(method) && path.Equals("/api/v1/preview", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var match = TemplateRoute().Match(path);

        if (!match.Success || !Guid.TryParse(match.Groups["id"].Value, out var id) || id.ToString() != templateId)
        {
            return false;
        }

        var rest = match.Groups["rest"].Value;

        return rest switch
        {
            "" => HttpMethods.IsGet(method) || HttpMethods.IsPut(method),
            "/versions" => HttpMethods.IsGet(method),
            _ when VersionRoute().IsMatch(rest) => HttpMethods.IsGet(method),
            _ when RestoreRoute().IsMatch(rest) => HttpMethods.IsPost(method),
            _ => false
        };
    }

    [GeneratedRegex(@"^/api/v1/templates/(?<id>[0-9a-fA-F-]{32,36})(?<rest>/.*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex TemplateRoute();

    [GeneratedRegex(@"^/versions/\d+$")]
    private static partial Regex VersionRoute();

    [GeneratedRegex(@"^/versions/\d+/restore$")]
    private static partial Regex RestoreRoute();
}
