using Microsoft.Extensions.Caching.Memory;

namespace HRIS.Web.Infrastructure;

/// <summary>
/// Menukar refresh token, tetapi paling banyak satu kali untuk setiap refresh token.
///
/// Identity API mencabut semua sesi bila refresh token lama dipakai ulang. Kalau dua request dari
/// browser yang sama (misalnya dua tab) memperbarui token bersamaan, request kedua akan memakai
/// token yang sudah ditukar dan user ter-logout. Karena itu hasil penukaran disimpan sebentar dan
/// dipakai ulang oleh request lain yang membawa refresh token lama yang sama.
/// </summary>
public class TokenRefresher(IdentityClient identity, IMemoryCache cache)
{
    private static readonly SemaphoreSlim Lock = new(1, 1);
    private static readonly TimeSpan RememberFor = TimeSpan.FromMinutes(1);

    public async Task<TokenResponse?> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var key = "refresh:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(refreshToken)));

        await Lock.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(key, out TokenResponse? cached))
                return cached;

            var result = await identity.RefreshAsync(refreshToken, ct);
            if (result is not null)
                cache.Set(key, result, RememberFor);
            return result;
        }
        finally
        {
            Lock.Release();
        }
    }
}
