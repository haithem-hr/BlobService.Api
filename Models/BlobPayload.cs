using System.ComponentModel.DataAnnotations;

namespace BlobService.Api.Models;

// Payload rows for the Database storage backend.
// Kept separate from the Blobs tracking table per the spec.
public class BlobPayload
{
    [Key]
    public string Id { get; set; } = default!;

    public byte[] Data { get; set; } = Array.Empty<byte>();
}
