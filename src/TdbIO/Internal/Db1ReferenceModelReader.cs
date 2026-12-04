using System.Text;

namespace TdbIO.Internal;

internal static class Db1ReferenceModelReader
{
    private const int TableKey = 55;
    private const int ExpectedRowSize = 361;
    private const int RevisionTableKey = 123;
    private const int RevisionRowSize = 142;
    private const int RevisionListOffset = 276;
    private const int CurrentHashOffset = 280;
    private const int HashWidth = 40;

    internal static IReadOnlyList<Db1ReferenceModel> Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        var rows = ReadRows(sections).ToList();
        if (rows.Count == 0) return [];

        var objects = TableRowIndex.Create(sections, ObjectRow.TableKey, ObjectRow.ExpectedRowSize);
        var positions = TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        var directions = TableRowIndex.Create(sections, CoordsysAxesRow.TableKey,
            CoordsysAxesRow.ExpectedRowSize, CoordsysAxesRow.IdOffset);
        var references = new List<Db1ReferenceModel>(rows.Count);
        foreach (var row in rows)
        {
            var body = row.Body.Span;
            int id = Bytes.I32(body, 0);
            long at = row.Offset + 1;
            string source = Bytes.Text(payload, at + 20, 256, row.TextEncoding, row.Text?.CodePage);
            Guid? objectGuid = null;
            ModelVector3D? location = null;
            CoordsysAxesRow? axes = null;
            if (TableRowIndex.FindUnique(objects, id)?.AsObject() is { Type: 48, Subtype: 0 } modelObject)
            {
                objectGuid = modelObject.Guid;
                if (TableRowIndex.FindUnique(positions, id) is { } origin)
                {
                    var coordinates = origin.AsCoordsys();
                    location = new ModelVector3D(coordinates.X, coordinates.Y, coordinates.Z);
                    axes = TableRowIndex.FindUnique(directions, coordinates.AttrId)?.AsCoordsysAxes();
                }
            }
            references.Add(new Db1ReferenceModel(row, id, objectGuid, source, Bytes.F64(body, 8),
                ReadBasePointGuid(payload, at + 322), location, axes)
            {
                CurrentRevisionHash = ReadCurrentHash(payload, row),
            });
        }
        return references.AsReadOnly();
    }

    internal static IEnumerable<Db1ReferenceModelRevision> ReadRevisions(ReadOnlyMemory<byte> payload,
        IReadOnlyList<TableSection> sections)
    {
        var models = ReadRows(sections).GroupBy(row => Bytes.I32(row.Body.Span, 0))
            .Where(group => group.Key > 0 && group.Count() == 1).ToList();
        if (models.Count == 0) yield break;

        var blocks = TableRowIndex.Create(sections, Db1IdListReader.TableKey, Db1IdListReader.ExpectedRowSize);
        var revisions = TableRowIndex.Create(sections, RevisionTableKey, RevisionRowSize);
        foreach (var model in models)
        {
            var row = model.First();
            string? currentHash = ReadCurrentHash(payload.Span, row);
            var listed = new List<Db1ReferenceModelRevision>();
            int current = -1;
            int matches = 0;
            foreach (var (id, offset) in Db1IdListReader.Read(blocks, row, RevisionListOffset, "reference model revision"))
            {
                if (TableRowIndex.FindUnique(revisions, id) is not { } revision)
                    throw FormatError.At("missing or ambiguous reference model revision", offset);
                string hash = Bytes.Text(payload.Span, revision.Offset + 5, HashWidth, revision.TextEncoding, revision.Text?.CodePage);
                if (hash.Equals(currentHash, StringComparison.OrdinalIgnoreCase))
                {
                    current = listed.Count;
                    matches++;
                }
                listed.Add(new Db1ReferenceModelRevision(revision, id, model.Key, hash, false));
            }
            if (matches == 1) listed[current] = listed[current] with { IsCurrentRevision = true };
            foreach (var revision in listed) yield return revision;
        }
    }

    private static IEnumerable<TableRow> ReadRows(IReadOnlyList<TableSection> sections) =>
        sections.Where(section => section.Key == TableKey && section.RowSize == ExpectedRowSize)
            .SelectMany(section => section.Rows).Where(row => row.IsActive);

    private static string? ReadCurrentHash(ReadOnlySpan<byte> payload, TableRow row)
    {
        string text = Bytes.Text(payload, row.Offset + 1 + CurrentHashOffset, HashWidth, row.TextEncoding, row.Text?.CodePage);
        return text.Length == 0 ? null : text;
    }

    private static Guid? ReadBasePointGuid(ReadOnlySpan<byte> payload, long offset)
    {
        string text = Bytes.Text(payload, offset, 39, Encoding.ASCII);
        if (text.Length == 0) return null;
        if (!Guid.TryParseExact(text, "D", out var guid))
            throw FormatError.At("Invalid reference model base point GUID", offset);
        return guid == Guid.Empty ? null : guid;
    }
}
