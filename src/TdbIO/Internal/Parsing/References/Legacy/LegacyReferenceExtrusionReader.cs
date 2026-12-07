namespace TdbIO.Internal;

internal static partial class LegacyReferenceRecordReader
{
    private const int ExtrusionFrameSize = 9 * sizeof(double);

    private static (LegacyReferenceCircularExtrusion Extrusion, double? WallThickness) ReadCircularExtrusion(
        byte[] data, int offset, int size, bool hollow)
    {
        var (origin, axisX, displacement, profileName, radiusOffset) =
            ReadExtrusionFrame(data, offset, size, hollow ? 2 * sizeof(double) : sizeof(double));
        double radius = Bytes.F64(data, radiusOffset);
        if (!double.IsFinite(radius) || radius <= 0)
            throw FormatError.At("Invalid reference cache circular profile dimensions", radiusOffset);

        var extrusion = new LegacyReferenceCircularExtrusion(origin, axisX, displacement, radius, profileName);
        if (!hollow) return (extrusion, null);
        int thicknessOffset = radiusOffset + sizeof(double);
        double thickness = Bytes.F64(data, thicknessOffset);
        if (!double.IsFinite(thickness) || thickness <= 0 || thickness >= radius)
            throw FormatError.At("Invalid reference cache circular hollow profile dimensions", thicknessOffset);
        return (extrusion, thickness);
    }

    private static LegacyReferenceRectangularExtrusion ReadRectangularExtrusion(byte[] data, int offset, int size)
    {
        var (origin, axisX, displacement, profileName, dimensionsOffset) =
            ReadExtrusionFrame(data, offset, size, 2 * sizeof(double));
        double xDimension = Bytes.F64(data, dimensionsOffset);
        double yDimension = Bytes.F64(data, dimensionsOffset + sizeof(double));
        if (!double.IsFinite(xDimension) || !double.IsFinite(yDimension) || xDimension <= 0 || yDimension <= 0)
            throw FormatError.At("Invalid reference cache rectangular profile dimensions", dimensionsOffset);
        return new LegacyReferenceRectangularExtrusion(origin, axisX, displacement, xDimension, yDimension, profileName);
    }

    private static LegacyReferenceISectionExtrusion ReadISectionExtrusion(byte[] data, int offset, int size)
    {
        var (origin, axisX, displacement, profileName, dimensionsOffset) =
            ReadExtrusionFrame(data, offset, size, 5 * sizeof(double));
        double width = ReadSectionLength(data, dimensionsOffset);
        double height = ReadSectionLength(data, dimensionsOffset + sizeof(double));
        double web = ReadSectionLength(data, dimensionsOffset + 2 * sizeof(double));
        double flange = ReadSectionLength(data, dimensionsOffset + 3 * sizeof(double));
        double root = ReadSectionLength(data, dimensionsOffset + 4 * sizeof(double), allowZero: true);
        return new LegacyReferenceISectionExtrusion(origin, axisX, displacement,
            new ProfileCatalogISection(height, width, web, flange, root), profileName);
    }

    private static LegacyReferenceAngleExtrusion ReadAngleExtrusion(byte[] data, int offset, int size)
    {
        // The final two saved fields have no confirmed dimensional meaning.
        var (origin, axisX, displacement, profileName, dimensionsOffset) =
            ReadExtrusionFrame(data, offset, size, 6 * sizeof(double));
        double height = ReadSectionLength(data, dimensionsOffset);
        double width = ReadSectionLength(data, dimensionsOffset + sizeof(double));
        double thickness = ReadSectionLength(data, dimensionsOffset + 2 * sizeof(double));
        double root = ReadSectionLength(data, dimensionsOffset + 3 * sizeof(double), allowZero: true);
        return new LegacyReferenceAngleExtrusion(origin, axisX, displacement,
            new ModelAngleSection(height, width, thickness), root, profileName);
    }

    private static LegacyReferenceChannelExtrusion ReadChannelExtrusion(byte[] data, int offset, int size)
    {
        // The two trailing words have no confirmed meaning. The saved mesh includes the flange taper.
        var (origin, axisX, displacement, profileName, dimensionsOffset) =
            ReadExtrusionFrame(data, offset, size, 7 * sizeof(double));
        double depth = ReadSectionLength(data, dimensionsOffset);
        double width = ReadSectionLength(data, dimensionsOffset + sizeof(double));
        double web = ReadSectionLength(data, dimensionsOffset + 2 * sizeof(double));
        double flange = ReadSectionLength(data, dimensionsOffset + 3 * sizeof(double));
        double root = ReadSectionLength(data, dimensionsOffset + 4 * sizeof(double), allowZero: true);
        return new LegacyReferenceChannelExtrusion(origin, axisX, displacement, depth, width, web, flange, root, profileName);
    }

    private static double ReadSectionLength(byte[] data, int offset, bool allowZero = false)
    {
        double value = Bytes.F64(data, offset);
        if (!double.IsFinite(value) || value < 0 || (!allowZero && value == 0))
            throw FormatError.At("Invalid reference cache steel profile dimension", offset);
        return value;
    }

    private static LegacyReferenceCustomExtrusion ReadCustomExtrusion(byte[] data, int offset, int size)
    {
        const int customProfileTailSize = 76;
        var (origin, axisX, displacement, profileName, _) = ReadExtrusionFrame(data, offset, size, customProfileTailSize);
        return new LegacyReferenceCustomExtrusion(origin, axisX, displacement, profileName);
    }

    private static (ModelVector3D Origin, ModelVector3D AxisX, ModelVector3D Displacement, string? ProfileName, int DimensionsOffset)
        ReadExtrusionFrame(byte[] data, int offset, int size, int dimensionsSize)
    {
        if (size < ExtrusionFrameSize + sizeof(uint) + dimensionsSize)
            throw FormatError.At("Invalid reference cache extrusion length", offset);
        var origin = ReadVector(data, offset);
        var axisX = ReadVector(data, offset + 3 * sizeof(double));
        var displacement = ReadVector(data, offset + 6 * sizeof(double));
        if (axisX == default || displacement == default)
            throw FormatError.At("Invalid reference cache extrusion frame", offset);
        int dimensionsOffset = offset + ExtrusionFrameSize;
        int end = offset + size;
        string? profileName = ReadAttributeText(data, ref dimensionsOffset, end);
        if (end - dimensionsOffset != dimensionsSize)
            throw FormatError.At("Invalid reference cache extrusion length", dimensionsOffset);
        return (origin, axisX, displacement, profileName, dimensionsOffset);
    }
}
