using BlobService.Api.Data;
using BlobService.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace BlobService.Api.Tests;

public class DatabaseStorageServiceTests
{
    private static AppDbContext NewDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task Round_trips_a_blob()
    {
        using var db = NewDb();
        var sut = new DatabaseStorageService(db);

        var payload = new byte[] { 42, 7, 255, 0, 13 };
        await sut.StoreAsync("abc", payload);

        var retrieved = await sut.RetrieveAsync("abc");
        Assert.Equal(payload, retrieved);
    }

    [Fact]
    public async Task Overwrites_existing_payload()
    {
        using var db = NewDb();
        var sut = new DatabaseStorageService(db);

        await sut.StoreAsync("abc", new byte[] { 1 });
        await sut.StoreAsync("abc", new byte[] { 2, 3 });

        var retrieved = await sut.RetrieveAsync("abc");
        Assert.Equal(new byte[] { 2, 3 }, retrieved);
    }

    [Fact]
    public async Task Returns_null_for_missing_payload()
    {
        using var db = NewDb();
        var sut = new DatabaseStorageService(db);
        Assert.Null(await sut.RetrieveAsync("nope"));
    }
}
