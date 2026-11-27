using ACCloud.DocumentStudio.Api.Security;
using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.UnitTests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.UnitTests;

public class EditorSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static EditorSessionTokens Tokens(TimeProvider clock, string key = "clave-de-sesiones-del-editor-para-pruebas")
        => new(Options.Create(new EditorOptions { SigningKey = key }), clock, NullLogger<EditorSessionTokens>.Instance);

    private static EditorSessionClaims Claims(Guid? template = null, int minutes = 60)
        => new(Guid.NewGuid(), Guid.NewGuid(), template, Now.AddMinutes(minutes).ToUnixTimeSeconds(), "abc");

    [Fact]
    public void Token_Round_Trips_Until_It_Expires()
    {
        var clock = new ManualClock(Now);
        var tokens = Tokens(clock);
        var claims = Claims(Guid.NewGuid());

        var token = tokens.Create(claims);

        Assert.StartsWith("dse_", token);
        Assert.Equal(claims, tokens.Validate(token));

        clock.Now = Now.AddMinutes(61);
        Assert.Null(tokens.Validate(token));
    }

    [Fact]
    public void Tampered_Or_Foreign_Tokens_Are_Rejected()
    {
        var clock = new ManualClock(Now);
        var token = Tokens(clock).Create(Claims());
        var dot = token.IndexOf('.');

        // Cambiar el contenido (p. ej. otro workspace o más duración) rompe la firma.
        var forged = Tokens(clock).Create(Claims(minutes: 9999));
        var mixed = forged[..forged.IndexOf('.')] + token[dot..];

        Assert.Null(Tokens(clock).Validate(mixed));
        Assert.Null(Tokens(clock, "otra-clave-de-sesiones-del-editor-pruebas").Validate(token));
        Assert.Null(Tokens(clock).Validate(token[..^2]));
        Assert.Null(Tokens(clock).Validate("dse_sin-punto"));
        Assert.Null(Tokens(clock).Validate("dsk_no-es-sesion"));
        Assert.Null(Tokens(clock).Validate(null));
    }

    [Fact]
    public void Short_Signing_Key_Is_Rejected()
    {
        Assert.Throws<InvalidOperationException>(() => Tokens(TimeProvider.System, "corta"));
    }

    [Theory]
    [InlineData("GET", "/api/v1/templates/{id}", true)]
    [InlineData("PUT", "/api/v1/templates/{id}", true)]
    [InlineData("GET", "/api/v1/templates/{id}/versions", true)]
    [InlineData("GET", "/api/v1/templates/{id}/versions/3", true)]
    [InlineData("POST", "/api/v1/templates/{id}/versions/3/restore", true)]
    [InlineData("POST", "/api/v1/preview", true)]
    [InlineData("GET", "/api/v1/editor/session", true)]
    [InlineData("DELETE", "/api/v1/templates/{id}", false)]
    [InlineData("POST", "/api/v1/templates/{id}/publish", false)]
    [InlineData("GET", "/api/v1/templates/{other}", false)]
    [InlineData("PUT", "/api/v1/templates/{other}", false)]
    [InlineData("GET", "/api/v1/templates", false)]
    [InlineData("POST", "/api/v1/templates", false)]
    [InlineData("POST", "/api/v1/documents", false)]
    [InlineData("GET", "/api/v1/api-keys", false)]
    [InlineData("POST", "/api/v1/editor-sessions", false)]
    [InlineData("POST", "/api/cfdi/render", false)]
    public void Template_Session_Only_Reaches_Its_Template(string method, string path, bool allowed)
    {
        var id = Guid.NewGuid();
        var resolved = path.Replace("{id}", id.ToString().ToUpperInvariant()).Replace("{other}", Guid.NewGuid().ToString());

        Assert.Equal(allowed, TemplateSessionScopeHandler.IsAllowed(method, resolved, id.ToString()));
    }

    [Fact]
    public void Frame_Ancestors_Only_Accept_Http_Origins()
    {
        var value = EditorHosting.BuildFrameAncestors(new EditorOptions
        {
            AllowedFrameAncestors = ["https://app.cliente.com/ruta", "javascript:alert(1)", "*", "http://localhost:3000"]
        });

        Assert.Equal("'self' https://app.cliente.com http://localhost:3000", value);
    }
}
