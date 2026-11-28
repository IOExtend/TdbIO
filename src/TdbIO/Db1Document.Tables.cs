using TdbIO.Internal;

namespace TdbIO;

public sealed partial class Db1Document
{
    /// <summary>Reads the table sections of the model database, from the first section to the end of
    /// <see cref="Payload"/>, which they must fill exactly. The rows are a view over the payload, so large tables cost no
    /// memory per row. Builds a new list on each call.</summary>
    /// <returns>The sections in file order: first the sections without a key, then the ones with a key.</returns>
    /// <exception cref="InvalidDataException">A section is malformed or cut, a section without a key follows one with a key,
    /// or bytes are left after the last section. The message names the section and the offset.</exception>
    public IReadOnlyList<TableSection> ReadTables() =>
        SectionWalker.Walk(Payload, SectionWalker.FindFirstSection(Payload.Span), 0, SectionMode.Db1, null, _textEncoding);

    /// <summary>Decodes the table sections into a connected, read-only object model of parts, assemblies, bolts, welds and attributes.</summary>
    /// <returns>A new <see cref="TeklaModel"/> representing the decoded model object graph.</returns>
    public TeklaModel ReadModel() => ModelBuilder.Build(this);

    /// <summary>Reads the drawing table (the section with key 27 and rows of 256 bytes) and decodes its rows. Builds a
    /// new list on each call.</summary>
    /// <returns>The drawings in file order; an empty list when the file has no drawing table. A file can hold text
    /// sections only, with no table-section area after the id map at all; that is an empty list too.</returns>
    /// <exception cref="InvalidDataException">The table-section area exists but a section in it is malformed, as
    /// <see cref="ReadTables"/>.</exception>
    public IReadOnlyList<DrawingRow> ReadDrawings()
    {
        int first;
        try
        {
            first = SectionWalker.FindFirstSection(Payload.Span);
        }
        catch (InvalidDataException)
        {
            // No table-section area: the payload ends after the id map or holds text sections only.
            return Array.Empty<DrawingRow>();
        }

        var section = SectionWalker.Walk(Payload, first, 0, SectionMode.Db1, null, _textEncoding)
            .FirstOrDefault(s => s.Key == DrawingRow.TableKey && s.RowSize == DrawingRow.ExpectedRowSize);
        return section?.AsDrawings() ?? Array.Empty<DrawingRow>();
    }
}
