using BlobService.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace BlobService.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Blob> Blobs => Set<Blob>();

    public DbSet<BlobPayload> BlobPayloads => Set<BlobPayload>();
}
