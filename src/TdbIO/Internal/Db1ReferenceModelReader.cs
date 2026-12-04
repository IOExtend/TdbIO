using System.Text;

namespace TdbIO.Internal;

internal static class Db1ReferenceModelReader
{
    private const int TableKey = 55;
    private const int ExpectedRowSize = 361;

    internal static IReadOnlyList<Db1ReferenceModel> Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        var rows = sections.Where(section => section.Key == TableKey && section.RowSize == ExpectedRowSize)
            .SelectMany(section => section.Rows).Where(row => row.IsActive).ToList();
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
                ReadBasePointGuid(payload, at + 322), location, axes));
        }
        return references.AsReadOnly();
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
