namespace TdbIO.Internal;

/// <summary>Decodes the supported layouts of DB1 table 251.</summary>
internal static class ModelViewReader
{
    internal const int LegacyRowSize = 1376;
    internal const int CurrentRowSize = 1416;
    internal const int NameOffset = 640;
    internal const int NameWidth = 84;
    internal const int RepresentationOffset = 852;
    internal const int FilterOffset = 1109;
    internal const int SettingsNameWidth = 257;

    private const ModelViewObjectTypes ModelMask = ModelViewObjectTypes.Points | ModelViewObjectTypes.Parts |
        ModelViewObjectTypes.Components | ModelViewObjectTypes.Bolts | ModelViewObjectTypes.Cuts |
        ModelViewObjectTypes.Welds | ModelViewObjectTypes.Fittings | ModelViewObjectTypes.Grids |
        ModelViewObjectTypes.BoltHoles | ModelViewObjectTypes.ReferenceObjects | ModelViewObjectTypes.ConstructionLines |
        ModelViewObjectTypes.ConstructionPlanes | ModelViewObjectTypes.Reinforcement | ModelViewObjectTypes.Loads |
        ModelViewObjectTypes.SurfaceTreatments | ModelViewObjectTypes.PourBreaks;
    internal static readonly ModelViewObjectTypes ComponentMask = DecodeComponents(uint.MaxValue);

    internal static ModelViewRow Decode(TableRow row)
    {
        var body = row.Body.Span;
        if (body.Length is not (LegacyRowSize or CurrentRowSize))
            throw FormatError.At("the model view row has an unsupported size", row.Offset);
        if (Bytes.I32(body, 0) != ModelViewRow.TableKey)
            throw FormatError.At("the model view row type does not match table 251", row.Offset + 1);

        try
        {
            return new ModelViewRow(Bytes.I32(body, 4), Bytes.Text(body, NameOffset, NameWidth, row.TextEncoding, row.Text?.CodePage),
                ReadCoordinate(body, 32), ReadCoordinate(body, 40),
                ReadVector(body, 64), ReadVector(body, 88), ReadVector(body, 264), ReadVector(body, 288),
                ReadVector(body, 552), ReadVector(body, 576))
            {
                ViewAxisZ = ReadVector(body, 112),
                ViewOrigin = ReadVector(body, 136),
                DisplayAxisZ = ReadVector(body, 312),
                DisplayOrigin = ReadVector(body, 336),
                DisplayOrientation = Bytes.I32(body, 20) switch
                {
                    0 or 2 => ModelViewDisplayOrientation.ViewPlane,
                    1 => ModelViewDisplayOrientation.ThreeDimensional,
                    _ => ModelViewDisplayOrientation.Unknown,
                },
                Projection = (Bytes.U32(body, 808) & 0x03) switch
                {
                    1 => ModelViewProjection.Orthographic,
                    2 => ModelViewProjection.Perspective,
                    _ => ModelViewProjection.Unknown,
                },
                FilterName = Bytes.Text(body, FilterOffset, SettingsNameWidth, row.TextEncoding, row.Text?.CodePage),
                RepresentationName = Bytes.Text(body, RepresentationOffset, SettingsNameWidth, row.TextEncoding, row.Text?.CodePage),
                Visibility = DecodeVisibility(body),
            };
        }
        catch (InvalidDataException e) when (e.Data[FormatError.OffsetKey] is long inner)
        {
            throw FormatError.At(FormatError.WithoutOffset(e.Message), row.Offset + 1 + inner, e.InnerException ?? e);
        }
    }

    private static ModelVector3D ReadVector(ReadOnlySpan<byte> body, int offset) =>
        new(ReadCoordinate(body, offset), ReadCoordinate(body, offset + 8), ReadCoordinate(body, offset + 16));

    private static double ReadCoordinate(ReadOnlySpan<byte> body, int offset)
    {
        double value = Bytes.F64(body, offset);
        if (!double.IsFinite(value))
            throw FormatError.At("the model view coordinate or depth must be finite", offset);
        return value;
    }

    private static ModelViewVisibility DecodeVisibility(ReadOnlySpan<byte> body)
    {
        var model = (ModelViewObjectTypes)Bytes.U32(body, 600) & ModelMask;
        if ((body[604] & 0x03) == 0x03)
            model |= ModelViewObjectTypes.Building;

        return new ModelViewVisibility(model, DecodeComponents(Bytes.U32(body, 608)));
    }

    private static ModelViewObjectTypes DecodeComponents(uint componentBits) =>
        ComponentFlag(componentBits, 1U << 7, ModelViewObjectTypes.Points) |
        ComponentFlag(componentBits, 1U << 8, ModelViewObjectTypes.Parts) |
        ComponentFlag(componentBits, 1U << 9, ModelViewObjectTypes.Components) |
        ComponentFlag(componentBits, 1U << 10, ModelViewObjectTypes.Bolts) |
        ComponentFlag(componentBits, 1U << 11, ModelViewObjectTypes.Cuts) |
        ComponentFlag(componentBits, 1U << 12, ModelViewObjectTypes.Welds) |
        ComponentFlag(componentBits, 1U << 13, ModelViewObjectTypes.Fittings) |
        ComponentFlag(componentBits, 1U << 18, ModelViewObjectTypes.BoltHoles) |
        ComponentFlag(componentBits, 1U << 25, ModelViewObjectTypes.ConstructionPlanes) |
        ComponentFlag(componentBits, 1U << 26, ModelViewObjectTypes.Reinforcement);

    private static ModelViewObjectTypes ComponentFlag(uint flags, uint mask, ModelViewObjectTypes type) =>
        (flags & mask) == 0 ? ModelViewObjectTypes.None : type;
}
