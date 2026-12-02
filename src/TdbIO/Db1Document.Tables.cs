using System.Globalization;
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

    /// <summary>Reads the drawing table (the section with key 27 and rows of 256 bytes) and decodes its rows, leaving
    /// out the deleted and superseded ones; <see cref="TableSection.AsDrawings"/> decodes every row of the section.
    /// Builds a new list on each call.</summary>
    /// <returns>The drawings in file order; an empty list when the file has no drawing table. A file whose section
    /// separators all open text sections has no table-section area; that is an empty list too.</returns>
    /// <exception cref="InvalidDataException">The tables cannot be read, as <see cref="ReadTables"/>, the drawing table
    /// has rows of another size, or a text value of a drawing does not decode.</exception>
    public IReadOnlyList<DrawingRow> ReadDrawings()
    {
        if (SectionWalker.HoldsOnlyTextSections(Payload.Span)) return [];
        var tables = ReadTables().Where(s => s.Key == DrawingRow.TableKey).ToList();
        var section = tables.Find(s => s.RowSize == DrawingRow.ExpectedRowSize);
        if (section is null && tables.Find(s => s.Rows.Count > 0) is { } other)
        {
            string problem = string.Create(CultureInfo.InvariantCulture,
                $"the drawing table has rows of {other.RowSize} bytes, not {DrawingRow.ExpectedRowSize}");
            throw FormatError.At(problem, other.Offset);
        }
        return section?.Rows.Where(r => !r.IsDeleted).Select(r => r.AsDrawing()).ToArray() ?? [];
    }

    /// <summary>Reads active grid plane labels from table 139, in file order.</summary>
    /// <returns>The active labels, or an empty list when the file has no label rows.</returns>
    /// <exception cref="InvalidDataException">The tables are malformed, the label table has rows of an unexpected size,
    /// or a label cannot be decoded.</exception>
    public IReadOnlyList<GridPlaneLabelRow> ReadGridPlaneLabels() =>
        ReadActiveRows(GridPlaneLabelRow.TableKey, GridPlaneLabelRow.ExpectedRowSize, "grid plane label", row => row.AsGridPlaneLabel());

    /// <summary>Reads active rectangular grid definitions from table 14, in file order.</summary>
    /// <returns>The active grid definitions, or an empty list when the file has no grid rows.</returns>
    /// <exception cref="InvalidDataException">The tables are malformed, the grid table has rows of an unexpected size,
    /// or a text value cannot be decoded.</exception>
    public IReadOnlyList<GridDefinitionRow> ReadGridDefinitions() =>
        ReadActiveRows(GridDefinitionRow.TableKey, GridDefinitionRow.ExpectedRowSize, "grid definition", row => row.AsGridDefinition());

    private IReadOnlyList<T> ReadActiveRows<T>(int key, int expectedSize, string name, Func<TableRow, T> decode)
    {
        if (SectionWalker.HoldsOnlyTextSections(Payload.Span)) return [];

        var rows = new List<T>();
        foreach (var section in ReadTables())
        {
            if (section.Key != key || section.Rows.Count == 0) continue;
            if (section.RowSize != expectedSize)
            {
                string problem = string.Create(CultureInfo.InvariantCulture,
                    $"the {name} table has rows of {section.RowSize} bytes, not {expectedSize}");
                throw FormatError.At(problem, section.Offset);
            }

            foreach (var row in section.Rows)
                if (row.IsActive)
                    rows.Add(decode(row));
        }
        return rows;
    }
}
