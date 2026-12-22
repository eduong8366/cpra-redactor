using Microsoft.EntityFrameworkCore;
using Redactor.Detection.Text;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Documents;

/// <summary>
/// Rebuilds a document's <see cref="CanonicalText"/> from what extraction stored (the text, the pages with
/// their letter boxes, and the words), so code that runs after extraction can build regions the same way the
/// rules did.
/// </summary>
internal static class CanonicalTextLoader
{
    /// <summary>Null when the document has no extracted text.</summary>
    public static async Task<CanonicalText?> LoadCanonicalTextAsync(this RedactorDbContext db, int documentId, CancellationToken cancellationToken)
    {
        var text = await db.DocumentTexts.AsNoTracking()
            .Where(t => t.DocumentId == documentId)
            .Select(t => t.Text)
            .FirstOrDefaultAsync(cancellationToken);
        if (text is null)
        {
            return null;
        }

        var pages = await db.DocumentPages.AsNoTracking()
            .Where(p => p.DocumentId == documentId)
            .OrderBy(p => p.PageNumber)
            .ToListAsync(cancellationToken);

        var words = await db.DocumentWords.AsNoTracking()
            .Where(w => w.DocumentId == documentId)
            .OrderBy(w => w.CharStart)
            .Select(w => new TextWord(w.PageNumber, w.LineIndex, w.CharStart, w.CharEnd, new BoundingBox(w.X0, w.Y0, w.X1, w.Y1)))
            .ToListAsync(cancellationToken);

        // Pages are in order and each page's letters ascend, so the concatenation is in reading order.
        var letters = pages.SelectMany(p => LetterBoxCodec.Decode(p.PageNumber, p.LetterBoxes)).ToList();

        return new CanonicalText(
            text,
            pages.Select(p => new TextPage(p.PageNumber, p.Width, p.Height, p.Rotation, p.CharStart, p.CharEnd)).ToList(),
            words,
            letters);
    }
}
