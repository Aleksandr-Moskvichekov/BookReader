using System.Text;
using BookReader.Storage;
using Microsoft.Extensions.Configuration;

namespace TestBookReader;

public class S3FileStorageServiceTests
{
    [Fact]
    public async Task EnsureBucket_DoesNotCreateExistingBucket()
    {
        var client = new FakeS3Client { BucketExists = true };
        var service = CreateService(client, "library");

        await service.EnsureBucketAsync();

        Assert.Null(client.CreatedBucket);
    }

    [Fact]
    public async Task EnsureBucket_CreatesMissingConfiguredBucket()
    {
        var client = new FakeS3Client { BucketExists = false };
        var service = CreateService(client, "library");

        await service.EnsureBucketAsync();

        Assert.Equal("library", client.CreatedBucket);
    }

    [Fact]
    public async Task UploadAsync_UsesConfiguredBucketSafeFileNameAndContentType()
    {
        var client = new FakeS3Client();
        var service = CreateService(client, "library");
        var content = Encoding.UTF8.GetBytes("book content");
        using var stream = new MemoryStream(content);

        var key = await service.UploadAsync(stream, Path.Combine("unsafe", "book.pdf"), "application/pdf", "covers");

        Assert.Equal("library", client.UploadedBucket);
        Assert.Equal("application/pdf", client.UploadedContentType);
        Assert.Equal(content, client.UploadedBytes);
        var keyParts = key.Split('/');
        Assert.Equal("covers", keyParts[0]);
        var nameParts = keyParts[1].Split('-', 2);
        Assert.True(Guid.TryParseExact(nameParts[0], "N", out _));
        Assert.Equal("book.pdf", nameParts[1]);
        Assert.Equal(key, client.UploadedKey);
    }

    [Fact]
    public async Task GetPresignedUrl_ConvertsMinutesToSeconds()
    {
        var client = new FakeS3Client { PresignedUrl = "https://s3.example/signed" };
        var service = CreateService(client, "library");

        var url = await service.GetPresignedUrlAsync("books/file.pdf", expiryMinutes: 7);

        Assert.Equal("https://s3.example/signed", url);
        Assert.Equal(420, client.PresignedExpirySeconds);
    }

    [Fact]
    public async Task DownloadAsync_ReturnsObjectContentTypeAndBytes()
    {
        var client = new FakeS3Client { ObjectContentType = "application/epub+zip", DownloadedBytes = [4, 5, 6] };
        var service = CreateService(client, "library");

        var result = await service.DownloadAsync("books/file.epub");

        Assert.Equal("library", client.RequestedInfoBucket);
        Assert.Equal("books/file.epub", client.RequestedInfoKey);
        Assert.Equal("library", client.DownloadBucket);
        Assert.Equal("books/file.epub", client.DownloadKey);
        Assert.Equal("application/epub+zip", result.ContentType);
        Assert.Equal(new byte[] { 4, 5, 6 }, result.Content);
    }

    [Fact]
    public async Task DownloadAsync_UsesDefaultContentTypeWhenMetadataHasNone()
    {
        var client = new FakeS3Client { ObjectContentType = null };
        var service = CreateService(client);

        var result = await service.DownloadAsync("books/file.bin");

        Assert.Equal("application/octet-stream", result.ContentType);
    }

    [Fact]
    public async Task DeleteAsync_ForwardsConfiguredBucketAndKey()
    {
        var client = new FakeS3Client();
        var service = CreateService(client, "library");

        await service.DeleteAsync("covers/cover.png");

        Assert.Equal("library", client.DeletedBucket);
        Assert.Equal("covers/cover.png", client.DeletedKey);
    }

    [Fact]
    public async Task Constructor_UsesDefaultBucketWhenConfigurationIsMissing()
    {
        var client = new FakeS3Client { BucketExists = false };
        var service = CreateService(client);

        await service.EnsureBucketAsync();

        Assert.Equal("books", client.CreatedBucket);
    }

    private static S3FileStorageService CreateService(FakeS3Client client, string? bucket = null)
    {
        var values = new Dictionary<string, string?>();
        if (bucket is not null)
            values["S3:Bucket"] = bucket;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new S3FileStorageService(client, configuration);
    }
}
