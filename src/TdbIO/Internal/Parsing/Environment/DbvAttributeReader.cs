namespace TdbIO.Internal;

/// <summary>Reads the recognized user-defined attribute sections in a DBV@ environment database.</summary>
internal static class DbvAttributeReader
{
    private enum SectionKind { Other, ObjectType, Definition, Assignment, Choice, Settings }

    public static DbvAttributeSchema Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        var objectTypes = new List<DbvAttributeObjectType>();
        var definitions = new List<DbvAttributeDefinition>();
        var assignments = new List<DbvAttributeAssignment>();
        var choices = new List<DbvAttributeChoice>();
        var settings = new List<DbvAttributeSettings>();
        var objectTypeIds = new HashSet<uint>();
        var definitionIds = new HashSet<uint>();
        var optionDefinitionIds = new HashSet<uint>();

        foreach (var section in sections)
        {
            var kind = GetKind(section);
            if (kind == SectionKind.Other) continue;

            foreach (var row in section.Rows)
            {
                if (!DbvReader.IsDataMarker(row.Marker)) continue;

                long body = row.Offset + 1;
                uint id = Bytes.U32(payload, body);
                switch (kind)
                {
                    case SectionKind.ObjectType:
                        if (!objectTypeIds.Add(id))
                            throw FormatError.At("duplicate DBV@ attribute object type ID", body);
                        objectTypes.Add(new DbvAttributeObjectType(row, id, DbvRowReader.ReadAsciiName(row, 21, "attribute")));
                        break;
                    case SectionKind.Definition:
                        if (!definitionIds.Add(id))
                            throw FormatError.At("duplicate DBV@ attribute definition ID", body);
                        bool hasOptionLayout = row.Body.Length == 104;
                        if (hasOptionLayout) optionDefinitionIds.Add(id);
                        definitions.Add(new DbvAttributeDefinition(row, id, DbvRowReader.ReadAsciiName(row, 21, "attribute"),
                            Bytes.Text(payload, body + 25, 63, row.TextEncoding),
                            hasOptionLayout ? Bytes.I32(payload, body + 88) : null));
                        break;
                    case SectionKind.Assignment:
                        assignments.Add(new DbvAttributeAssignment(row, id, Bytes.U32(payload, body + 4), Bytes.U32(payload, body + 8)));
                        break;
                    case SectionKind.Choice:
                        choices.Add(new DbvAttributeChoice(row, id, Bytes.U32(payload, body + 4), Bytes.U32(payload, body + 8),
                            Bytes.I32(payload, body + 12), Bytes.Text(payload, body + 16, 61, row.TextEncoding)));
                        break;
                    case SectionKind.Settings:
                        settings.Add(new DbvAttributeSettings(row, id, Bytes.U32(payload, body + 20), Bytes.U32(payload, body + 8) switch
                        {
                            0 => false,
                            1 => true,
                            _ => null,
                        }));
                        break;
                }
            }
        }

        foreach (var assignment in assignments)
        {
            if (!objectTypeIds.Contains(assignment.ObjectTypeId))
                throw FormatError.At("DBV@ attribute assignment references an unknown object type", assignment.Row.Offset + 5);
            if (!definitionIds.Contains(assignment.AttributeId))
                throw FormatError.At("DBV@ attribute assignment references an unknown definition", assignment.Row.Offset + 9);
        }

        foreach (var choice in choices)
            if (!optionDefinitionIds.Contains(choice.AttributeId))
                throw FormatError.At("DBV@ attribute choice references an unknown option definition", choice.Row.Offset + 5);

        return new DbvAttributeSchema(objectTypes, definitions, assignments, choices, settings);
    }

    private static SectionKind GetKind(TableSection section) => section.RowSize switch
    {
        25 when section.Descriptors is [1, 1, 0] => SectionKind.ObjectType,
        32 when section.Descriptors is [1, 1, 0, 0, 0, 0, 0, 0, 0] => SectionKind.Settings,
        12 when section.Descriptors is [1, 1, 1, 1] => SectionKind.Assignment,
        104 or 116 when section.Descriptors is [1, 1, 0, 0, 0, 0, 0, 1] => SectionKind.Definition,
        172 when section.Descriptors is [1, 1, 0, 0, 0, 1] => SectionKind.Definition,
        77 when section.Descriptors is [1, 1, 1, 0, 0, 0] => SectionKind.Choice,
        _ => SectionKind.Other,
    };
}
