using System.Security.Cryptography;
using System.Text;

namespace BlobService.Api.Services;

public class LocalStorageOptions
{
    public string Path { get; set; } = "./storage";
}

public class LocalStorageService : IBlobStorageService
{
    private readonly string _root;

    public LocalStorageService(LocalStorageOptions options)
    {
        _root = Path.GetFullPath(options.Path);
        Directory.CreateDirectory(_root);
    }

    public string BackendName => "local";

    public async Task StoreAsync(string id, byte[] data, CancellationToken ct = default)
    {
        var path = ResolvePath(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, data, ct);
    }

    public async Task<byte[]?> RetrieveAsync(string id, CancellationToken ct = default)
    {
        var path = ResolvePath(id);
        if (!File.Exists(path)) return null;
        return await File.ReadAllBytesAsync(path, ct);
    }

    // Blob IDs can be arbitrary strings (including paths, slashes, etc). Hashing the
    // ID gives us a safe, flat, collision-resistant filename regardless of content.
    private string ResolvePath(string id)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(id));
        var name = Convert.ToHexString(hash).ToLowerInvariant();
        // Shard by first two hex chars to keep directories from exploding.
        return Path.Combine(_root, name[..2], name);
    }
}
