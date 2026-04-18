using System.Globalization;
using BlobService.Api.Data;
using BlobService.Api.Models;
using BlobService.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BlobService.Api.Controllers;

[ApiController]
[Route("v1/blobs")]
public class BlobsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IBlobStorageService _storage;

    public BlobsController(AppDbContext db, IBlobStorageService storage)
    {
        _db = db;
        _storage = storage;
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateBlobRequest? request, CancellationToken ct)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Id))
            return BadRequest(new { error = "id is required" });
        if (request.Data is null)
            return BadRequest(new { error = "data is required" });

        if (!TryDecodeBase64(request.Data, out var bytes))
            return BadRequest(new { error = "data is not valid base64" });

        // Reject duplicates — IDs must be unique. (A PUT-on-id semantic would be
        // the alternative; the spec doesn't call for it.)
        var exists = await _db.Blobs.AnyAsync(b => b.Id == request.Id, ct);
        if (exists)
            return Conflict(new { error = "id already exists" });

        await _storage.StoreAsync(request.Id, bytes, ct);

        var blob = new Blob
        {
            Id = request.Id,
            Size = bytes.LongLength,
            CreatedAt = DateTime.UtcNow,
            Backend = _storage.BackendName,
        };
        _db.Blobs.Add(blob);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(Get), new { id = blob.Id }, ToResponse(blob, request.Data));
    }

    [HttpGet("{*id}")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var blob = await _db.Blobs.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (blob is null) return NotFound(new { error = "not found" });

        var bytes = await _storage.RetrieveAsync(id, ct);
        if (bytes is null) return NotFound(new { error = "payload missing from backend" });

        return Ok(ToResponse(blob, Convert.ToBase64String(bytes)));
    }

    private static BlobResponse ToResponse(Blob blob, string base64) => new()
    {
        Id = blob.Id,
        Data = base64,
        Size = blob.Size.ToString(CultureInfo.InvariantCulture),
        // Force Gregorian + UTC so non-Gregorian system calendars don't leak through.
        CreatedAt = DateTime.SpecifyKind(blob.CreatedAt, DateTimeKind.Utc)
            .ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
    };

    private static bool TryDecodeBase64(string input, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();
        if (string.IsNullOrEmpty(input)) return false;
        try
        {
            bytes = Convert.FromBase64String(input);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
