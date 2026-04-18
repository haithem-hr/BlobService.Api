using System.Net;
using System.Security.Cryptography;
using System.Text;
using BlobService.Api.Services;

namespace BlobService.Api.Tests;

public class S3StorageServiceTests
{
    private static (S3StorageService sut, CapturingHandler handler) NewSut()
    {
        var handler = new CapturingHandler();
        var http = new HttpClient(handler);
        var sut = new S3StorageService(http, new S3StorageOptions
        {
            Endpoint = "http://minio:9000",
            Region = "us-east-1",
            Bucket = "blobs",
            AccessKey = "minioadmin",
            SecretKey = "minioadmin",
            UsePathStyle = true,
        });
        return (sut, handler);
    }

    [Fact]
    public async Task Put_signs_request_with_required_headers()
    {
        var (sut, handler) = NewSut();
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK);

        var payload = Encoding.UTF8.GetBytes("hello");
        await sut.StoreAsync("some/id", payload);

        var req = handler.LastRequest!;
        Assert.Equal(HttpMethod.Put, req.Method);
        Assert.Equal("http://minio:9000/blobs/some/id", req.RequestUri!.ToString());

        Assert.True(req.Headers.Contains("x-amz-date"));
        Assert.True(req.Headers.Contains("x-amz-content-sha256"));
        var expectedHash = ToHex(SHA256.HashData(payload));
        Assert.Equal(expectedHash, req.Headers.GetValues("x-amz-content-sha256").Single());

        var auth = req.Headers.GetValues("Authorization").Single();
        Assert.StartsWith("AWS4-HMAC-SHA256", auth);
        Assert.Contains("Credential=minioadmin/", auth);
        Assert.Contains("/us-east-1/s3/aws4_request", auth);
        Assert.Contains("SignedHeaders=host;x-amz-content-sha256;x-amz-date", auth);
        Assert.Matches(@"Signature=[0-9a-f]{64}", auth);
    }

    [Fact]
    public async Task Get_returns_null_on_404()
    {
        var (sut, handler) = NewSut();
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        var result = await sut.RetrieveAsync("missing");

        Assert.Null(result);
    }

    [Fact]
    public async Task Get_returns_payload_on_200()
    {
        var (sut, handler) = NewSut();
        var payload = new byte[] { 9, 8, 7, 6 };
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(payload),
        };

        var result = await sut.RetrieveAsync("anything");

        Assert.Equal(payload, result);
    }

    [Fact]
    public async Task Throws_on_unexpected_status()
    {
        var (sut, handler) = NewSut();
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent("<Error>AccessDenied</Error>"),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.StoreAsync("id", new byte[] { 1 }));
    }

    private static string ToHex(byte[] bytes)
    {
        var sb = new StringBuilder(bytes.Length * 2);
        foreach (var b in bytes) sb.Append(b.ToString("x2"));
        return sb.ToString();
    }

    private class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } =
            _ => new HttpResponseMessage(HttpStatusCode.OK);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(Responder(request));
        }
    }
}
