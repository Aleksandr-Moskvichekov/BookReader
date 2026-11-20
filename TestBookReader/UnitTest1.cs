using System.IO.Compression;
using System.Text;
using BookReader.Services;

namespace TestBookReader;

public class UploadedBookFormatValidatorTests
{
    [Theory]
    [InlineData("novel.fb2", "application/x-fictionbook+xml")]
    [InlineData("novel.epub", "application/epub+zip")]
    [InlineData("novel.pdf", "application/pdf")]
    [InlineData("novel.txt", "text/plain")]
    [InlineData("novel.unknown", "application/octet-stream")]
    public void GetContentType_ReturnsTypeForFileExtension(string fileName, string expected)
    {
        Assert.Equal(expected, UploadedBookFormatValidator.GetContentType(fileName));
    }

    [Theory]
    [InlineData("novel.FB2", "<?xml version=\"1.0\"?><FictionBook />", true)]
    [InlineData("novel.fb2", "<Other />", false)]
    [InlineData("novel.fb2", "<FictionBook>", false)]
    public void IsValid_ValidatesFb2Xml(string fileName, string content, bool expected)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        Assert.Equal(expected, UploadedBookFormatValidator.IsValid(fileName, stream));
    }

    [Theory]
    [InlineData("novel.pdf", "%PDF-1.7 content", true)]
    [InlineData("novel.pdf", "not a PDF", false)]
    [InlineData("novel.pdf", "%PDF", false)]
    public void IsValid_ValidatesPdfSignature(string fileName, string content, bool expected)
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(content));

        Assert.Equal(expected, UploadedBookFormatValidator.IsValid(fileName, stream));
    }

    [Theory]
    [InlineData("novel.txt", "Обычный текст\nСтрока 2", true)]
    [InlineData("novel.txt", "Текст\u0001с управляющим символом", false)]
    public void IsValid_ValidatesTextContent(string fileName, string content, bool expected)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        Assert.Equal(expected, UploadedBookFormatValidator.IsValid(fileName, stream));
    }

    [Fact]
    public void IsValid_ReturnsFalseForUnknownExtension()
    {
        using var stream = new MemoryStream([1, 2, 3]);

        Assert.False(UploadedBookFormatValidator.IsValid("novel.bin", stream));
    }

    [Theory]
    [InlineData("novel.pdf", "application/pdf; charset=binary", "%PDF-1.7", true)]
    [InlineData("novel.pdf", "text/plain", "%PDF-1.7", false)]
    [InlineData("novel.unknown", "application/octet-stream", "data", false)]
    public void IsValid_WithContentTypeChecksTypeAndContent(
        string fileName,
        string contentType,
        string content,
        bool expected)
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(content));

        Assert.Equal(expected, UploadedBookFormatValidator.IsValid(fileName, contentType, stream));
    }

    [Fact]
    public void IsValid_AcceptsValidEpubArchive()
    {
        using var stream = CreateEpub();

        Assert.True(UploadedBookFormatValidator.IsValid("novel.epub", stream));
    }

    [Fact]
    public void IsValid_RejectsEpubWithInvalidMimeType()
    {
        using var stream = CreateEpub(mimeType: "application/zip");

        Assert.False(UploadedBookFormatValidator.IsValid("novel.epub", stream));
    }

    [Fact]
    public void IsValid_RejectsEpubWithPackagePathTraversal()
    {
        using var stream = CreateEpub(packagePath: "../package.opf");

        Assert.False(UploadedBookFormatValidator.IsValid("novel.epub", stream));
    }

    [Fact]
    public void IsValid_RejectsCorruptEpubArchive()
    {
        using var stream = new MemoryStream([1, 2, 3]);

        Assert.False(UploadedBookFormatValidator.IsValid("novel.epub", stream));
    }

    [Fact]
    public void IsValid_RejectsXmlWithDocumentType()
    {
        const string content = "<!DOCTYPE FictionBook [<!ENTITY x 'unsafe'>]><FictionBook>&x;</FictionBook>";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        Assert.False(UploadedBookFormatValidator.IsValid("novel.fb2", stream));
    }

    [Fact]
    public void IsValid_RejectsInvalidUtf8Text()
    {
        using var stream = new MemoryStream([0xC3, 0x28]);

        Assert.False(UploadedBookFormatValidator.IsValid("novel.txt", stream));
    }

    [Fact]
    public void IsValid_ReturnsFalseWhenFileNameHasNoExtension()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("content"));

        Assert.False(UploadedBookFormatValidator.IsValid("novel", stream));
    }

    [Theory]
    [InlineData("cover.jpg", "image/jpeg", "ffd8ff")]
    [InlineData("cover.png", "image/png", "89504e470d0a1a0a")]
    [InlineData("cover.webp", "image/webp", "524946460000000057454250")]
    public void IsValidCover_AcceptsMatchingImageSignature(string fileName, string contentType, string signature)
    {
        using var stream = new MemoryStream(Convert.FromHexString(signature));

        Assert.True(UploadedBookFormatValidator.IsValidCover(fileName, contentType, stream));
    }

    [Theory]
    [InlineData("cover.jpg", "image/png", "ffd8ff")]
    [InlineData("cover.png", "image/png", "0000000000000000")]
    [InlineData("cover.gif", "image/gif", "47494638")]
    public void IsValidCover_RejectsUnsupportedTypeOrSignature(string fileName, string contentType, string signature)
    {
        using var stream = new MemoryStream(Convert.FromHexString(signature));

        Assert.False(UploadedBookFormatValidator.IsValidCover(fileName, contentType, stream));
    }

    [Theory]
    [InlineData("cover.jpg", "image/jpeg")]
    [InlineData("cover.jpeg", "image/jpeg")]
    [InlineData("cover.png", "image/png")]
    [InlineData("cover.webp", "image/webp")]
    [InlineData("cover.gif", null)]
    public void GetCoverContentType_ReturnsTypeForSupportedExtensions(string fileName, string? expected)
    {
        Assert.Equal(expected, UploadedBookFormatValidator.GetCoverContentType(fileName));
    }

    [Theory]
    [InlineData("cover.jpg", "image/jpeg", "ffd8")]
    [InlineData("cover.png", "image/png", "89504e")]
    [InlineData("cover.webp", "image/webp", "52494646")]
    public void IsValidCover_RejectsTruncatedSignatures(string fileName, string contentType, string signature)
    {
        using var stream = new MemoryStream(Convert.FromHexString(signature));

        Assert.False(UploadedBookFormatValidator.IsValidCover(fileName, contentType, stream));
    }

    [Fact]
    public void IsValidCover_AcceptsCaseInsensitiveContentTypeWithParameters()
    {
        using var stream = new MemoryStream(Convert.FromHexString("89504e470d0a1a0a"));

        Assert.True(UploadedBookFormatValidator.IsValidCover("cover.PNG", " IMAGE/PNG; charset=binary ", stream));
    }

    private static MemoryStream CreateEpub(
        string mimeType = "application/epub+zip",
        string packagePath = "OPS/package.opf")
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var mimeEntry = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using (var writer = new StreamWriter(mimeEntry.Open(), Encoding.ASCII))
                writer.Write(mimeType);

            var containerEntry = archive.CreateEntry("META-INF/container.xml");
            using (var writer = new StreamWriter(containerEntry.Open(), Encoding.UTF8))
                writer.Write($"<container xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\"><rootfiles><rootfile full-path=\"{packagePath}\" /></rootfiles></container>");

            var packageEntry = archive.CreateEntry("OPS/package.opf");
            using (var writer = new StreamWriter(packageEntry.Open(), Encoding.UTF8))
                writer.Write("<package xmlns=\"http://www.idpf.org/2007/opf\" />");
        }

        stream.Position = 0;
        return stream;
    }
}
