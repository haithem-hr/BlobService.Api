using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace BlobService.Api.Services;

public class S3StorageOptions
{
    public string Endpoint { get; set; } = "http://localhost:9000";
    public string Region { get; set; } = "us-east-1";
    public string Bucket { get; set; } = "blobs";
    public string AccessKey { get; set; } = default!;
    public string SecretKey { get; set; } = default!;
    // MinIO and most self-hosted S3s use path-style addressing.
    public bool UsePathStyle { get; set; } = true;
}

// Talks to any S3-compatible service over HTTP with a hand-rolled AWS Signature V4.
// Per the spec, no S3 SDK is used.
public class S3StorageService : IBlobStorageService
{
    private readonly HttpClient _http;
    private readonly S3StorageOptions _opt;

    public S3StorageService(HttpClient http, S3StorageOptions options)
    {
        _http = http;
        _opt = options;
    }

    public string BackendName => "s3";

    public async Task StoreAsync(string id, byte[] data, CancellationToken ct = default)
    {
        var request = BuildRequest(HttpMethod.Put, id, data);
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"S3 PUT failed: {(int)response.StatusCode} {response.ReasonPhrase}. {body}");
        }
    }

    public async Task<byte[]?> RetrieveAsync(string id, CancellationToken ct = default)
    {
        var request = BuildRequest(HttpMethod.Get, id, payload: null);
        using var response = await _http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"S3 GET failed: {(int)response.StatusCode} {response.ReasonPhrase}. {body}");
        }
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private HttpRequestMessage BuildRequest(HttpMethod method, string id, byte[]? payload)
    {
        var endpoint = new Uri(_opt.Endpoint);
        var key = EncodeObjectKey(id);

        var host = endpoint.Host + (endpoint.IsDefaultPort ? "" : $":{endpoint.Port}");
        var path = _opt.UsePathStyle
            ? $"/{Uri.EscapeDataString(_opt.Bucket)}/{key}"
            : $"/{key}";
        var fullUri = new Uri($"{endpoint.Scheme}://{host}{path}");

        var now = DateTime.UtcNow;
        var amzDate = now.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var dateStamp = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var payloadBytes = payload ?? Array.Empty<byte>();
        var payloadHash = ToHex(SHA256.HashData(payloadBytes));

        var request = new HttpRequestMessage(method, fullUri);
        request.Headers.Host = host;
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);

        if (payload is not null)
        {
            request.Content = new ByteArrayContent(payload);
            request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/octet-stream");
        }

        // --- Canonical request ---
        // Signed headers: host, x-amz-content-sha256, x-amz-date (lowercase, sorted).
        var canonicalHeaders =
            $"host:{host}\n" +
            $"x-amz-content-sha256:{payloadHash}\n" +
            $"x-amz-date:{amzDate}\n";
        const string signedHeaders = "host;x-amz-content-sha256;x-amz-date";

        var canonicalRequest =
            $"{method.Method}\n" +
            $"{path}\n" +
            $"\n" + // empty query string
            $"{canonicalHeaders}\n" +
            $"{signedHeaders}\n" +
            $"{payloadHash}";

        // --- String to sign ---
        var credentialScope = $"{dateStamp}/{_opt.Region}/s3/aws4_request";
        var stringToSign =
            "AWS4-HMAC-SHA256\n" +
            $"{amzDate}\n" +
            $"{credentialScope}\n" +
            ToHex(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)));

        // --- Signing key derivation ---
        var kDate = HmacSha256(Encoding.UTF8.GetBytes("AWS4" + _opt.SecretKey), dateStamp);
        var kRegion = HmacSha256(kDate, _opt.Region);
        var kService = HmacSha256(kRegion, "s3");
        var kSigning = HmacSha256(kService, "aws4_request");
        var signature = ToHex(HmacSha256(kSigning, stringToSign));

        var authorization =
            $"AWS4-HMAC-SHA256 Credential={_opt.AccessKey}/{credentialScope}, " +
            $"SignedHeaders={signedHeaders}, Signature={signature}";
        request.Headers.TryAddWithoutValidation("Authorization", authorization);

        return request;
    }

    // Object keys must be URL-encoded per path segment. S3/MinIO preserve '/' as
    // a separator; everything else gets percent-encoded.
    private static string EncodeObjectKey(string id)
    {
        var parts = id.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = Uri.EscapeDataString(parts[i]);
        }
        return string.Join('/', parts);
    }

    private static byte[] HmacSha256(byte[] key, string data)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
    }

    private static string ToHex(byte[] bytes)
    {
        var sb = new StringBuilder(bytes.Length * 2);
        foreach (var b in bytes) sb.Append(b.ToString("x2"));
        return sb.ToString();
    }
}
