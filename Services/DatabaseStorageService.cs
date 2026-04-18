using BlobService.Api.Data;
using BlobService.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace BlobService.Api.Services;

public class DatabaseStorageService : IBlobStorageService
{
    private readonly AppDbContext _db;

    public DatabaseStorageService(AppDbContext db)
    {
        _db = db;
    }

    public string BackendName => "database";

    public async Task StoreAsync(string id, byte[] data, CancellationToken ct = default)
    {
        var existing = await _db.BlobPayloads.FindAsync(new object[] { id }, ct);
        if (existing is null)
        {
            _db.BlobPayloads.Add(new BlobPayload { Id = id, Data = data });
        }
        else
        {
            existing.Data = data;
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<byte[]?> RetrieveAsync(string id, CancellationToken ct = default)
    {
        var row = await _db.BlobPayloads.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return row?.Data;
    }
}
