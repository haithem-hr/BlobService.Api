using System.ComponentModel.DataAnnotations;

namespace BlobService.Api.Models;

public class Blob
{
    [Key]
    public string Id { get; set; } = default!;

    public long Size { get; set; }

    public DateTime CreatedAt { get; set; }

    public string Backend { get; set; } = default!;
}
