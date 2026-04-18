using System.Security.Cryptography;
using System.Text;

namespace BlobService.Api.Middleware;

public class AuthOptions
{
    public string Token { get; set; } = default!;
}

public class AuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly byte[] _expected;
    private readonly PathString[] _publicPaths;

    public AuthMiddleware(RequestDelegate next, AuthOptions options)
    {
        _next = next;
        if (string.IsNullOrWhiteSpace(options.Token))
            throw new InvalidOperationException("Auth:Token is not configured.");
        _expected = Encoding.UTF8.GetBytes(options.Token);
        _publicPaths = new PathString[] { "/", "/index.html", "/health" };
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        // Only guard the API surface; static UI and health are public.
        var path = ctx.Request.Path;
        var isApi = path.StartsWithSegments("/v1");
        if (!isApi)
        {
            await _next(ctx);
            return;
        }

        if (!TryGetBearer(ctx, out var provided) || !FixedTimeEquals(provided, _expected))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            ctx.Response.Headers.WWWAuthenticate = "Bearer";
            await ctx.Response.WriteAsJsonAsync(new { error = "unauthorized" });
            return;
        }

        await _next(ctx);
    }

    private static bool TryGetBearer(HttpContext ctx, out byte[] token)
    {
        token = Array.Empty<byte>();
        var header = ctx.Request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (string.IsNullOrEmpty(header) || !header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;
        token = Encoding.UTF8.GetBytes(header[prefix.Length..].Trim());
        return token.Length > 0;
    }

    private static bool FixedTimeEquals(byte[] a, byte[] b)
        => CryptographicOperations.FixedTimeEquals(a, b);
}
