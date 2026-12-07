namespace HRIS.Web.Infrastructure;

/// <summary>
/// Meneruskan alamat IP dan browser pengguna ke Identity API, untuk riwayat login.
/// Web memanggil API langsung di jaringan internal, jadi tanpa ini yang tercatat adalah alamat container Web.
/// IP sudah dibaca dari X-Forwarded-For gateway oleh <c>UseForwardedHeaders</c>.
/// </summary>
public class ClientInfoHandler(IHttpContextAccessor http) : DelegatingHandler
{
    public const string IpHeader = "X-Client-IP";
    public const string UserAgentHeader = "X-Client-User-Agent";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var context = http.HttpContext;
        if (context is not null)
        {
            var ip = context.Connection.RemoteIpAddress;
            if (ip is not null)
                request.Headers.TryAddWithoutValidation(IpHeader, (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString());

            var agent = context.Request.Headers.UserAgent.ToString();
            if (!string.IsNullOrWhiteSpace(agent))
                request.Headers.TryAddWithoutValidation(UserAgentHeader, agent.Length <= 512 ? agent : agent[..512]);
        }
        return base.SendAsync(request, cancellationToken);
    }
}
