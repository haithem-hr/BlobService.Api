namespace BlobService.Api.Services;

public interface IBlobStorageService
{
    string BackendName { get; }

    Task StoreAsync(string id, byte[] data, CancellationToken ct = default);

    Task<byte[]?> RetrieveAsync(string id, CancellationToken ct = default);
}
