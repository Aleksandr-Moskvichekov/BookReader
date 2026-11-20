using S3Storage;

namespace TestBookReader;

internal sealed class FakeS3Client : IS3Client
{
    public bool BucketExists { get; set; } = true;
    public string? ObjectContentType { get; set; } = "application/pdf";
    public byte[] DownloadedBytes { get; set; } = [1, 2, 3];
    public string PresignedUrl { get; set; } = "https://s3.example/presigned";
    public string? CreatedBucket { get; private set; }
    public string? UploadedBucket { get; private set; }
    public string? UploadedKey { get; private set; }
    public string? UploadedContentType { get; private set; }
    public byte[]? UploadedBytes { get; private set; }
    public string? DeletedBucket { get; private set; }
    public string? DeletedKey { get; private set; }
    public int PresignedExpirySeconds { get; private set; }
    public string? RequestedInfoBucket { get; private set; }
    public string? RequestedInfoKey { get; private set; }
    public string? DownloadBucket { get; private set; }
    public string? DownloadKey { get; private set; }

    public Task CreateBucketAsync(string bucket)
    {
        CreatedBucket = bucket;
        return Task.CompletedTask;
    }

    public Task<bool> BucketExistsAsync(string bucket) => Task.FromResult(BucketExists);

    public Task<List<string>> ListBucketsAsync() => throw new NotSupportedException();
    public Task DeleteBucketAsync(string bucket) => throw new NotSupportedException();
    public Task UploadBytesAsync(string bucket, string key, byte[] data, string contentType = "application/octet-stream") => throw new NotSupportedException();

    public async Task UploadAsync(string bucket, string key, Stream data, string contentType = "application/octet-stream")
    {
        UploadedBucket = bucket;
        UploadedKey = key;
        UploadedContentType = contentType;
        using var buffer = new MemoryStream();
        await data.CopyToAsync(buffer);
        UploadedBytes = buffer.ToArray();
    }

    public Task UploadTextAsync(string bucket, string key, string text) => throw new NotSupportedException();
    public Task UploadFileAsync(string bucket, string key, string localPath) => throw new NotSupportedException();

    public Task<byte[]> DownloadBytesAsync(string bucket, string key)
    {
        DownloadBucket = bucket;
        DownloadKey = key;
        return Task.FromResult(DownloadedBytes);
    }

    public Task<string> DownloadTextAsync(string bucket, string key) => throw new NotSupportedException();
    public Task DownloadAsync(string bucket, string key, Stream destination) => throw new NotSupportedException();
    public Task DownloadFileAsync(string bucket, string key, string localPath) => throw new NotSupportedException();
    public Task<bool> ObjectExistsAsync(string bucket, string key) => throw new NotSupportedException();

    public Task<ObjectInfo> GetObjectInfoAsync(string bucket, string key)
    {
        RequestedInfoBucket = bucket;
        RequestedInfoKey = key;
        return Task.FromResult(new ObjectInfo { Key = key, ContentType = ObjectContentType });
    }

    public Task<List<ObjectInfo>> ListObjectsAsync(string bucket, string? prefix = null, int maxKeys = 1000) => throw new NotSupportedException();

    public Task DeleteObjectAsync(string bucket, string key)
    {
        DeletedBucket = bucket;
        DeletedKey = key;
        return Task.CompletedTask;
    }

    public Task DeleteObjectsAsync(string bucket, IEnumerable<string> keys) => throw new NotSupportedException();

    public string GetPresignedUrl(string bucket, string key, int expirySeconds = 3600)
    {
        PresignedExpirySeconds = expirySeconds;
        return PresignedUrl;
    }

    public Task MultipartUploadAsync(string bucket, string key, Stream data, string contentType = "application/octet-stream", long partSize = 8388608L, int parallelism = 4) => throw new NotSupportedException();
    public Task<string> BeginChunkedUploadAsync(string bucket, string key, string contentType = "application/octet-stream") => throw new NotSupportedException();
    public Task<string> UploadChunkAsync(string bucket, string key, string uploadId, int partNumber, Stream chunk) => throw new NotSupportedException();
    public Task FinishChunkedUploadAsync(string bucket, string key, string uploadId, Dictionary<int, string> eTags) => throw new NotSupportedException();
    public Task CancelChunkedUploadAsync(string bucket, string key, string uploadId) => throw new NotSupportedException();

    public void Dispose()
    {
    }
}
