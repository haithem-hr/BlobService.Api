using System.Text;
using BlobService.Api.Services;

namespace BlobService.Api.Tests;

public class LocalStorageServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LocalStorageService _sut;

    public LocalStorageServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "blobsvc-test-" + Guid.NewGuid().ToString("N"));
        _sut = new LocalStorageService(new LocalStorageOptions { Path = _tempDir });
    }

    [Fact]
    public async Task Round_trips_a_blob()
    {
        var payload = Encoding.UTF8.GetBytes("Hello Simple Storage World!");
        await _sut.StoreAsync("my/id", payload);

        var retrieved = await _sut.RetrieveAsync("my/id");

        Assert.NotNull(retrieved);
        Assert.Equal(payload, retrieved);
    }

    [Fact]
    public async Task Handles_ids_containing_slashes_and_unsafe_chars()
    {
        var weird = "../../etc/passwd?weird&id";
        var payload = new byte[] { 1, 2, 3, 4, 5 };
        await _sut.StoreAsync(weird, payload);

        var retrieved = await _sut.RetrieveAsync(weird);

        Assert.Equal(payload, retrieved);
        // Sanity: the weird id did not escape the root directory.
        Assert.True(Directory.EnumerateFiles(_tempDir, "*", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public async Task Returns_null_for_missing_blob()
    {
        var result = await _sut.RetrieveAsync("does-not-exist");
        Assert.Null(result);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
