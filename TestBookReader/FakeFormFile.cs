using Microsoft.AspNetCore.Http;

namespace TestBookReader;

internal sealed class FakeFormFile : IFormFile
{
    private readonly byte[] _content;

    public FakeFormFile(string fileName, string contentType, byte[] content, long? reportedLength = null)
    {
        FileName = fileName;
        ContentType = contentType;
        _content = content;
        Length = reportedLength ?? content.LongLength;
        Headers = new HeaderDictionary();
    }

    public string ContentDisposition => string.Empty;
    public string ContentType { get; }
    public string FileName { get; }
    public IHeaderDictionary Headers { get; }
    public long Length { get; }
    public string Name => "file";

    public void CopyTo(Stream target)
    {
        using var source = OpenReadStream();
        source.CopyTo(target);
    }

    public async Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
    {
        await using var source = OpenReadStream();
        await source.CopyToAsync(target, cancellationToken);
    }

    public Stream OpenReadStream() => new MemoryStream(_content, writable: false);
}
