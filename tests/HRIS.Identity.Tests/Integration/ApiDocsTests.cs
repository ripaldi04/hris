using System.Net;
using System.Text.Json;

namespace HRIS.Identity.Tests.Integration;

public class ApiDocsTests(DevelopmentIdentityApiFactory factory) : IClassFixture<DevelopmentIdentityApiFactory>
{
    [Fact]
    public async Task Dokumen_openapi_berisi_skema_jwt_dan_komentar_xml()
    {
        var json = await factory.CreateClient().GetStringAsync("/openapi/v1.json");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("HRIS Identity API", root.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal("bearer", root.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer").GetProperty("scheme").GetString());

        var paths = root.GetProperty("paths");
        var login = paths.GetProperty("/auth/login").GetProperty("post");
        Assert.Equal("Login dengan email dan password.", login.GetProperty("summary").GetString());
        Assert.False(login.TryGetProperty("security", out _)); // login tidak butuh token

        var me = paths.GetProperty("/auth/me").GetProperty("get");
        Assert.True(me.TryGetProperty("security", out _)); // butuh token
    }

    [Fact]
    public async Task Halaman_scalar_tersedia()
    {
        var r = await factory.CreateClient().GetAsync("/scalar");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("text/html", r.Content.Headers.ContentType?.MediaType);
    }
}
