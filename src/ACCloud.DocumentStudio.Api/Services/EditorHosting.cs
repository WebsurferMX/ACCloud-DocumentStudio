using ACCloud.DocumentStudio.Application.Accounts;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Api.Services;

/// <summary>
/// Sirve el editor (React, compilado en wwwroot/editor) desde /editor. Las
/// páginas no necesitan API key: el editor se autentica después, con el token
/// de sesión que llega en el fragmento de la URL.
/// </summary>
public static class EditorHosting
{
    public const string BasePath = "/editor";

    public static WebApplication UseDocumentStudioEditor(this WebApplication app)
    {
        var frameAncestors = BuildFrameAncestors(app.Services.GetRequiredService<IOptions<EditorOptions>>().Value);
        var index = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "editor", "index.html");

        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(BasePath))
            {
                var headers = context.Response.Headers;

                headers.ContentSecurityPolicy =
                    "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; "
                    + "img-src 'self' data: blob: https:; connect-src 'self'; object-src 'none'; "
                    + $"base-uri 'self'; frame-ancestors {frameAncestors}";
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "no-referrer";
            }

            await next();
        });

        app.UseStaticFiles();

        // /editor, /editor/ y las rutas del editor (/editor/templates/{id}, …): siempre index.html.
        // Los recursos (/editor/assets/…) tienen extensión y los sirve UseStaticFiles.
        app.MapGet($"{BasePath}/{{**path:nonfile}}", () =>
                File.Exists(index)
                    ? Results.File(index, "text/html; charset=utf-8")
                    : Results.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: "Editor no compilado",
                        detail: "Compila el editor: npm install y npm run build en src/ACCloud.DocumentStudio.Editor."))
            .AllowAnonymous()
            .ExcludeFromDescription();

        return app;
    }

    internal static string BuildFrameAncestors(EditorOptions options)
    {
        var origins = options.AllowedFrameAncestors
            .Where(o => Uri.TryCreate(o, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            .Select(o => new Uri(o).GetLeftPart(UriPartial.Authority));

        return string.Join(' ', new[] { "'self'" }.Concat(origins));
    }
}
