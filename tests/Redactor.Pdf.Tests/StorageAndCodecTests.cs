using Redactor.Detection.Text;
using Redactor.Infrastructure.Documents;
using Redactor.Tests.Shared;

namespace Redactor.Pdf.Tests;

public sealed class LetterBoxCodecTests
{
    [Fact]
    public void Letters_round_trip_within_float_precision()
    {
        TextLetter[] letters =
        [
            new(3, 100, 101, new BoundingBox(72.125, 700.5, 78.75, 712.25)),
            new(3, 101, 103, new BoundingBox(78.75, 700.5, 90.0001, 712.25)),
        ];

        var decoded = LetterBoxCodec.Decode(3, LetterBoxCodec.Encode(letters));

        decoded.Count.ShouldBe(2);
        decoded[1].PageNumber.ShouldBe(3);
        (decoded[1].CharStart, decoded[1].CharEnd).ShouldBe((101, 103));
        decoded[1].Box.X1.ShouldBe(90.0001, tolerance: 0.001);
        decoded[0].Box.ShouldBe(letters[0].Box);
    }

    [Fact]
    public void A_page_without_letters_round_trips()
    {
        LetterBoxCodec.Decode(1, LetterBoxCodec.Encode([])).ShouldBeEmpty();
    }

    [Fact]
    public void Real_extraction_round_trips_and_compresses()
    {
        var text = new PdfPigExtractor().Extract(TestPdfs.Text(Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 40).ToArray()));

        var blob = LetterBoxCodec.Encode(text.Letters);
        var decoded = LetterBoxCodec.Decode(1, blob);

        decoded.Select(l => (l.CharStart, l.CharEnd)).ShouldBe(text.Letters.Select(l => (l.CharStart, l.CharEnd)));
        blob.Length.ShouldBeLessThan(text.Letters.Count * 22);
    }

    [Fact]
    public void Unknown_data_is_rejected()
    {
        Should.Throw<InvalidDataException>(() => LetterBoxCodec.Decode(1, [9, 9, 9]));
    }
}

public sealed class FileSystemDocumentStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "redactor-store-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task Saves_reads_and_deletes_a_file()
    {
        var store = new FileSystemDocumentStore(_root);
        byte[] content = [1, 2, 3, 4];

        await store.SaveAsync("documents/abc-123.pdf", new MemoryStream(content));
        await using (var read = await store.OpenReadAsync("documents/abc-123.pdf"))
        {
            using var copy = new MemoryStream();
            await read.CopyToAsync(copy);
            copy.ToArray().ShouldBe(content);
        }

        await store.DeleteAsync("documents/abc-123.pdf");
        await Should.ThrowAsync<FileNotFoundException>(() => store.OpenReadAsync("documents/abc-123.pdf"));
    }

    [Fact]
    public async Task Deleting_a_missing_file_succeeds()
    {
        await new FileSystemDocumentStore(_root).DeleteAsync("documents/missing.pdf");
    }

    [Fact]
    public async Task An_existing_file_is_never_overwritten()
    {
        var store = new FileSystemDocumentStore(_root);
        await store.SaveAsync("documents/once.pdf", new MemoryStream([1]));

        await Should.ThrowAsync<IOException>(() => store.SaveAsync("documents/once.pdf", new MemoryStream([2])));
    }

    [Theory]
    [InlineData("../outside.pdf")]
    [InlineData("documents/../../outside.pdf")]
    [InlineData("/etc/passwd")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData("documents\\a.pdf")]
    [InlineData("Documents/A.pdf")]
    [InlineData("")]
    public async Task Keys_that_could_escape_the_root_are_rejected(string key)
    {
        var store = new FileSystemDocumentStore(_root);

        await Should.ThrowAsync<ArgumentException>(() => store.SaveAsync(key, new MemoryStream([1])));
        await Should.ThrowAsync<ArgumentException>(() => store.OpenReadAsync(key));
    }
}
