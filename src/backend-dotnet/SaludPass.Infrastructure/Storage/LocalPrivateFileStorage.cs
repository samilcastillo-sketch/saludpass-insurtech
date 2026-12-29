using Microsoft.Extensions.Configuration;
using SaludPass.Application.Interfaces;

namespace SaludPass.Infrastructure.Storage;

/// <summary>
/// Almacenamiento privado en disco (fuera de wwwroot) para desarrollo local.
/// Intercambiable por Amazon S3 / MinIO implementando IPrivateFileStorage.
/// </summary>
public class LocalPrivateFileStorage : IPrivateFileStorage
{
    private readonly string _rootDirectory;

    public LocalPrivateFileStorage(IConfiguration configuration)
    {
        var configured = configuration["Storage:LocalPrivatePath"];
        _rootDirectory = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(AppContext.BaseDirectory, "private_uploads")
            : configured;

        Directory.CreateDirectory(_rootDirectory);
    }

    public async Task<string> SaveAsync(byte[] content, string contentType, CancellationToken ct = default)
    {
        var ext = contentType.ToLowerInvariant() switch
        {
            "application/pdf" => ".pdf",
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            _ => ".bin"
        };

        var storageKey = $"{DateTime.UtcNow:yyyyMMdd}_{Guid.NewGuid():N}{ext}";
        var fullPath = ResolveSafePath(storageKey);

        await File.WriteAllBytesAsync(fullPath, content, ct);
        return storageKey;
    }

    public async Task<byte[]?> ReadAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (!File.Exists(fullPath))
            return null;

        return await File.ReadAllBytesAsync(fullPath, ct);
    }

    private string ResolveSafePath(string storageKey)
    {
        // Prevención estricta contra path traversal.
        var fileName = Path.GetFileName(storageKey);
        var fullRoot = Path.GetFullPath(_rootDirectory);
        var combined = Path.GetFullPath(Path.Combine(fullRoot, fileName));

        if (!combined.StartsWith(fullRoot, StringComparison.Ordinal))
            throw new InvalidOperationException("Ruta de almacenamiento inválida.");

        return combined;
    }
}
