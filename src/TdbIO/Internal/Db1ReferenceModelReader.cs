using System.Text;

namespace TdbIO.Internal;

internal static class Db1ReferenceModelReader
{
    internal const int TableKey = 55;
    internal const int ExpectedRowSize = 361;
    internal const int ObjectIdentityTableKey = 75;
    private const int ObjectIdentityRowSize = 140;
    private const int ReferenceObjectRelationType = 48;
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
        var phases = TableRowIndex.Create(sections, ObjectPhaseRow.TableKey, ObjectPhaseRow.ExpectedRowSize);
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
            int? phaseNumber = null;
            if (TableRowIndex.FindUnique(objects, id)?.AsObject() is { Type: 48, Subtype: 0 } modelObject)
            {
                objectGuid = modelObject.Guid;
                phaseNumber = TableRowIndex.FindUnique(phases, id)?.AsObjectPhase().PhaseNumber;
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
                PhaseNumber = phaseNumber,
            });
        }
        return references.AsReadOnly();
    }

    internal static IReadOnlyList<Db1ReferenceModelObjectIdentity> ReadObjectIdentities(IReadOnlyList<TableSection> sections) =>
        ReadObjectIdentityRows(sections).Select(entry =>
            new Db1ReferenceModelObjectIdentity(entry.Row, entry.Id, entry.ObjectGuid, ReadIfcGlobalId(entry.Row))
            {
                ReferenceModelId = entry.ReferenceModelId,
            }).ToList().AsReadOnly();

    internal static IEnumerable<(TableRow Row, int Id, Guid ObjectGuid, int? ReferenceModelId)> ReadObjectIdentityRows(
        IReadOnlyList<TableSection> sections)
    {
        var identities = TableRowIndex.Create(sections, ObjectIdentityTableKey, ObjectIdentityRowSize);
        if (identities.Count == 0) yield break;

        var objects = TableRowIndex.Create(sections, ObjectRow.TableKey, ObjectRow.ExpectedRowSize);
        var referenceModelIds = ReadRows(sections)
            .GroupBy(row => Bytes.I32(row.Body.Span, 0))
            .Where(group => group.Count() == 1 &&
                TableRowIndex.FindUnique(objects, group.Key)?.AsObject() is { Type: 48, Subtype: 0 })
            .Select(group => group.Key)
            .ToHashSet();
        var ownership = sections
            .Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) == ReferenceObjectRelationType)
            .ToLookup(row => Bytes.I32(row.Body.Span, 12));
        foreach (var group in identities)
        {
            int id = group.Key;
            if (TableRowIndex.FindUnique(identities, id) is not { } row ||
                TableRowIndex.FindUnique(objects, id)?.AsObject() is not { Type: 48, Subtype: 0 } obj)
                continue;

            int? referenceModelId = null;
            if (TableRowIndex.FindUnique(ownership, id) is { } relation)
            {
                int owner = Bytes.I32(relation.Body.Span, 8);
                if (owner != id && referenceModelIds.Contains(owner)) referenceModelId = owner;
            }

            yield return (row, id, obj.Guid, referenceModelId);
        }
    }

    private static string? ReadIfcGlobalId(TableRow row)
    {
        var body = row.Body.Span;
        if (Bytes.I32(body, 12) != 2) return null;

        var encoded = body.Slice(20, 22);
        long offset = row.Offset + 21;
        if (encoded[0] is < (byte)'0' or > (byte)'3' || Bytes.U16(body, 42) != 0)
            throw FormatError.At("Invalid reference object IFC GlobalId", offset);
        foreach (byte digit in encoded)
            if (!char.IsAsciiLetterOrDigit((char)digit) && digit is not ((byte)'_' or (byte)'$'))
                throw FormatError.At("Invalid reference object IFC GlobalId", offset);

        return Encoding.ASCII.GetString(encoded);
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
                var entry = ReadRevision(payload.Span, revision, id, model.Key);
                if (entry.Hash.Equals(currentHash, StringComparison.OrdinalIgnoreCase))
                {
                    current = listed.Count;
                    matches++;
                }
                listed.Add(entry);
            }
            if (matches == 1) listed[current] = listed[current] with { IsCurrentRevision = true };
            foreach (var revision in listed) yield return revision;
        }
    }

    private static Db1ReferenceModelRevision ReadRevision(ReadOnlySpan<byte> payload, TableRow row, int id, int owner)
    {
        long at = row.Offset + 1;
        string hash = Bytes.Text(payload, at + 4, HashWidth, row.TextEncoding, row.Text?.CodePage);
        string path = Bytes.Text(payload, at + 60, 82, row.TextEncoding, row.Text?.CodePage);
        string fileName = path[(path.AsSpan().LastIndexOfAny('/', '\\') + 1)..];
        return new Db1ReferenceModelRevision(row, id, owner, hash, false)
        {
            FileName = fileName,
            ImportedAtUtc = DateTimeOffset.FromUnixTimeSeconds(Bytes.U32(row.Body.Span, 48)),
            OwnerId = Bytes.I32(row.Body.Span, 52),
            SourceModifiedAtUtc = DateTimeOffset.FromUnixTimeSeconds(Bytes.U32(row.Body.Span, 56)),
            CachedRelativePath = GetCachedRelativePath(hash, fileName),
        };
    }

    private static string? GetCachedRelativePath(string hash, string fileName)
    {
        if (hash.Length is not (39 or 40) || !hash.All(char.IsAsciiHexDigit)) return null;
        string extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension switch
        {
            ".ifc" or ".ifczip" => $"datastorage/ref/{hash}.ifczip",
            ".dwg" or ".dxf" or ".skp" or ".obj" => $"datastorage/ref/{hash}{extension}",
            _ => null,
        };
    }

    internal static IEnumerable<TableRow> ReadRows(IReadOnlyList<TableSection> sections) =>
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
