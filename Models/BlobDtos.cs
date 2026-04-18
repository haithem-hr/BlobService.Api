using System.Text.Json.Serialization;

namespace BlobService.Api.Models;

public class CreateBlobRequest
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("data")]
    public string? Data { get; set; }
}

public class BlobResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = default!;

    [JsonPropertyName("data")]
    public string Data { get; set; } = default!;

    [JsonPropertyName("size")]
    public string Size { get; set; } = default!;

    [JsonPropertyName("created_at")]
    public string CreatedAt { get; set; } = default!;
}
