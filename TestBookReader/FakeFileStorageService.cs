using BookReader.Storage;

namespace TestBookReader;

internal sealed class FakeFileStorageService : IFileStorageService
{
    public List<string> DeletedKeys { get; } = [];
    public List<UploadedObject> UploadedObjects { get; } = [];
    public Exception? UploadException { get; set; }
    public Exception? DeleteException { get; set; }
    public Dictionary<string, Exception> DeleteExceptions { get; } = new(StringComparer.Ordinal);
    public Exception? PresignedUrlException { get; set; }
    public Exception? DownloadException { get; set; }
    public string PresignedUrl { get; set; } = "https://storage.example/file";
    public byte[] DownloadContent { get; set; } = [1, 2, 3];
    public string DownloadContentType { get; set; } = "application/octet-stream";

    public async Task<string> UploadAsync(Stream stream, string fileName, string contentType, string folder = "books")
    {
        if (UploadException is not null)
            throw UploadException;

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        var key = $"{folder}/{fileName}";
        UploadedObjects.Add(new UploadedObject(key, fileName, contentType, buffer.ToArray()));
        return key;
    }

    public Task<string> GetPresignedUrlAsync(string key, int expiryMinutes = 15)
    {
        if (PresignedUrlException is not null)
            throw PresignedUrlException;

        return Task.FromResult(PresignedUrl);
    }

    public Task<(byte[] Content, string ContentType)> DownloadAsync(string key)
    {
        if (DownloadException is not null)
            throw DownloadException;

        return Task.FromResult((DownloadContent, DownloadContentType));
    }

    public Task DeleteAsync(string key)
    {
        DeletedKeys.Add(key);
        if (DeleteExceptions.TryGetValue(key, out var deleteException))
            return Task.FromException(deleteException);
        return DeleteException is null ? Task.CompletedTask : Task.FromException(DeleteException);
    }

    public Task EnsureBucketAsync() => Task.CompletedTask;

    internal sealed record UploadedObject(string Key, string FileName, string ContentType, byte[] Content);
}
