namespace TdbIO.Internal;

/// <summary>Resolves the stored definition of type-47, subtype-9 reinforcement.</summary>
internal sealed class ReinforcementSubtype9Reader(IReadOnlyList<TableSection> sections,
    IReadOnlyDictionary<int, string> stringPool, ILookup<int, TableRow> geometryPoints,
    ModelCoordinateRows coordinateRows, ILookup<int, TableRow> valueBlocks)
{
    private const int ClassOffset = 4;
    private readonly ILookup<int, TableRow> attributes = TableRowIndex.Create(sections, 114, 58);
    private readonly ILookup<int, TableRow> blocks = TableRowIndex.Create(sections, Db1IdListReader.TableKey,
        Db1IdListReader.ExpectedRowSize);
    private readonly ILookup<int, TableRow> elements8 = TableRowIndex.Create(sections, 115, 28, alternateRowSize: 32);
    private readonly ILookup<int, TableRow> elements12 = TableRowIndex.Create(sections, 117, 32);
    private readonly ILookup<int, TableRow> elementSettings = TableRowIndex.Create(sections, 150, 12);
    private readonly ILookup<int, TableRow> settings = TableRowIndex.Create(sections, ReinforcementPathReader.SettingsTableKey,
        ReinforcementPathReader.SettingsRowSize);

    internal static void Link(IReadOnlyList<TableSection> sections, IReadOnlyList<ModelReinforcement> reinforcements,
        IReadOnlyDictionary<int, string> stringPool, ILookup<int, TableRow> geometryPoints,
        ModelCoordinateRows coordinateRows, ILookup<int, TableRow> valueBlocks, Func<int, ModelObject?> findObject)
    {
        if (!reinforcements.Any(reinforcement => reinforcement.Subtype == 9)) return;
        var definitions = TableRowIndex.Create(sections, 113, 28, alternateRowSize: 36);
        var associations = TableRowIndex.Create(sections, 145, 12);
        if (definitions.Count == 0 && associations.Count == 0) return;

        var reader = new ReinforcementSubtype9Reader(sections, stringPool, geometryPoints, coordinateRows, valueBlocks);
        foreach (var reinforcement in reinforcements)
        {
            if (reinforcement.Subtype != 9) continue;
            if (TableRowIndex.FindUnique(definitions, reinforcement.Id) is { } definition)
            {
                var attributesRow = TableRowIndex.FindUnique(reader.attributes, Bytes.I32(definition.Body.Span, 4));
                // The class is stored in the linked attribute row independently of the geometry layout.
                if (attributesRow is { } classRow)
                    reinforcement.Class = Bytes.I32(classRow.Body.Span, ClassOffset);
                var body = definition.Body.Span;
                reinforcement.StoredBarOffsets = reader.ReadBarOffsets(definition);
                if (reinforcement.StoredBarOffsets.HasValue && Bytes.I32(body, 8) > 0 && Bytes.I32(body, 12) > 0)
                    reinforcement.BarOffsetDefinition = reader.ReadDefinition(reinforcement.Id, definition, attributesRow);
                else if (body[16..].IndexOfAnyExcept((byte)0) < 0)
                    reinforcement.StoredSubtype9Definition = reader.ReadDefinition(reinforcement.Id, definition, attributesRow);
                if (reinforcement.StoredSubtype9Definition?.Attributes is { } stored)
                {
                    reinforcement.Grade = stored.Grade;
                    reinforcement.Size = stored.Size;
                }
            }
            if (TableRowIndex.FindUnique(associations, reinforcement.Id) is { } association)
            {
                var relatedSets = reader.ReadAssociationIds(association, 4);
                var parts = reader.ReadAssociationIds(association, 8);
                reinforcement.StoredSubtype9Associations = new(relatedSets, parts);
                reinforcement.RelatedRebarSets = relatedSets.Select(findObject).OfType<ModelReinforcement>()
                    .Where(set => set.Subtype == 9).ToList().AsReadOnly();
                reinforcement.AssociatedRebarSetParts = parts.Select(findObject).OfType<ModelPart>().ToList().AsReadOnly();
            }
        }
    }

    private ReinforcementBarOffsets? ReadBarOffsets(TableRow definition)
    {
        const int linkOffset = 24;
        var body = definition.Body.Span;
        if (body.Length != 36 || body[16..linkOffset].IndexOfAnyExcept((byte)0) >= 0 ||
            body[(linkOffset + sizeof(int))..].IndexOfAnyExcept((byte)0) >= 0)
            return null;

        int id = Bytes.I32(body, linkOffset);
        if (id <= 0 || TableRowIndex.FindUnique(valueBlocks, id) is not { } block ||
            Bytes.I32(block.Body.Span, ReinforcementPathReader.NextBlockIdOffset) != 0 ||
            Bytes.I32(block.Body.Span, ReinforcementPathReader.ComponentCountOffset) != 3)
            return null;

        var values = ReinforcementPathReader.ReadScalarValues(id, definition.Offset + 1 + linkOffset, valueBlocks);
        return new ReinforcementBarOffsets(Optional(values[0]), Optional(values[1]), Optional(values[2]));

        static double? Optional(double value) => value == int.MinValue ? null : value;
    }

    private ModelReinforcementSubtype9Definition ReadDefinition(int id, TableRow definition, TableRow? attributesRow) =>
        new(attributesRow is { } row ? ReadAttributes(row) : null,
            ReadElements(definition, 8, elements8, hasSettingsLink: false),
            ReadElements(definition, 12, elements12, hasSettingsLink: true))
        {
            StoredFrame = ReadFrame(id),
        };

    private ModelReinforcementFrame? ReadFrame(int id)
    {
        if (TableRowIndex.FindUnique(coordinateRows.Origins, id) is not { } origin) return null;
        CoordsysRow coordinates = origin.AsCoordsys();
        return TableRowIndex.FindUnique(coordinateRows.Directions, coordinates.AttrId) is { } basis
            ? ReinforcementPathReader.ReadFrame(coordinates, origin.Offset + 1, basis)
            : null;
    }

    private ReinforcementSubtype9Attributes ReadAttributes(TableRow attribute)
    {
        var body = attribute.Body.Span;
        const int scalarOffset = 24;
        double value = Bytes.F64(body, scalarOffset);
        if (!double.IsFinite(value))
            throw FormatError.At("reinforcement subtype-9 attribute value must be finite", attribute.Offset + 1 + scalarOffset);

        return new ReinforcementSubtype9Attributes(Bytes.I32(body, 0),
            stringPool.GetValueOrDefault(Bytes.I32(body, 8)), stringPool.GetValueOrDefault(Bytes.I32(body, 12)),
            stringPool.GetValueOrDefault(Bytes.I32(body, 16)), stringPool.GetValueOrDefault(Bytes.I32(body, 20)), value)
        {
            Class = Bytes.I32(body, ClassOffset),
        };
    }

    private IReadOnlyList<ReinforcementSubtype9Element> ReadElements(TableRow definition, int definitionOffset,
        ILookup<int, TableRow> elements, bool hasSettingsLink)
    {
        const int pointsOffset = 4;
        const int settingsOffset = 28;
        var result = new List<ReinforcementSubtype9Element>();
        foreach (var (elementId, offset) in ReadIdList(definition, definitionOffset))
        {
            if (TableRowIndex.FindUnique(elements, elementId) is not { } element)
                throw FormatError.At("missing or ambiguous reinforcement subtype-9 element", offset);

            int pointListId = Bytes.I32(element.Body.Span, pointsOffset);
            var points = GeometryPointListReader.Read(geometryPoints[pointListId], element.Offset + 1 + pointsOffset);
            var body = element.Body.Span;
            result.Add(new ReinforcementSubtype9Element(elementId, pointListId, points)
            {
                StoredSettings = hasSettingsLink ? ReadSettings(Bytes.I32(element.Body.Span, settingsOffset)) : null,
                LegFacePlacement = !hasSettingsLink && body.Length == 32 && Bytes.I32(body, 12) == 0 &&
                    Bytes.I32(body, 24) == 0 && Bytes.I32(body, 28) is var reversed && reversed is 0 or 1 &&
                    Bytes.F64(body, 16) is var faceOffset && double.IsFinite(faceOffset)
                        ? new(Bytes.I32(body, 8), faceOffset, reversed == 1) : null,
            });
        }
        return result.AsReadOnly();
    }

    private IReadOnlyList<int> ReadAssociationIds(TableRow row, int offset) =>
        ReadIdList(row, offset).Select(entry => entry.Id).ToList().AsReadOnly();

    private IEnumerable<(int Id, long Offset)> ReadIdList(TableRow row, int fieldOffset) =>
        Db1IdListReader.Read(blocks, row, fieldOffset, "reinforcement subtype-9");

    private ReinforcementSubtype9Settings? ReadSettings(int id)
    {
        if (TableRowIndex.FindUnique(elementSettings, id) is not { } row) return null;
        const int valueListOffset = 8;
        var body = row.Body.Span;
        int settingsId = Bytes.I32(body, 4);
        int valueListId = Bytes.I32(body, valueListOffset);
        var setting = TableRowIndex.FindUnique(settings, settingsId);
        return new ReinforcementSubtype9Settings(id, settingsId, valueListId,
            setting is { } first ? Bytes.I32(first.Body.Span, ReinforcementPathReader.SpacingModeOffset) : null,
            setting is { } second ? Bytes.I32(second.Body.Span, ReinforcementPathReader.OtherSpacingModeOffset) : null,
            ReinforcementPathReader.ReadScalarValues(valueListId, row.Offset + 1 + valueListOffset, valueBlocks))
        {
            RequestedBarCount = setting is { } stored ? ReadRequestedCount(stored.Body.Span) : null,
        };
    }

    private static int? ReadRequestedCount(ReadOnlySpan<byte> body) =>
        Bytes.I32(body, 4) == 0 && Bytes.I32(body, 8) == 5 && Bytes.I32(body, 16) == 0 &&
        Bytes.I32(body, 20) == 1 && Bytes.I32(body, 24) == 1 && Bytes.I32(body, 28) == 2 &&
        Bytes.I32(body, 32) == 1 && Bytes.I32(body, 36) is > 0 and var count &&
        body[40..].IndexOfAnyExcept((byte)0) < 0 ? count : null;
}
