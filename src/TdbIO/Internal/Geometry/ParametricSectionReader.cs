using System.Globalization;

namespace TdbIO.Internal;

internal static class ParametricSectionReader
{
    internal static ModelTaperedISection? ReadTaperedISection(ObjectRow part, PartAttrRow attributes, string parameters,
        PositioningRow? positioning, ModelPartFrame? frame, ModelPoint? startPoint)
    {
        if (part is not { Type: 2, Subtype: 0 } || attributes is not { ObjType: 2, FormType: 0, Profile: "PHI" } ||
            frame is not { } local || startPoint is not { } start ||
            ReadSectionOffsets(positioning) is not { Plane: 1, Depth: 0, Start: 0, End: 0, Width: 0 } offsets)
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        Span<Range> fields = stackalloc Range[6];
        if (values.Split(fields, '-') != 5 ||
            !ReadPositiveNumber(values[fields[0]], out double startHeight) ||
            !ReadPositiveNumber(values[fields[1]], out double endHeight) ||
            !ReadPositiveNumber(values[fields[2]], out double web) ||
            ReadRectangleDimensions(values[fields[3]], allowX: false) is not { } flange ||
            ReadRectangleDimensions(values[fields[4]], allowX: false) != flange ||
            flange.Width <= web || Math.Min(startHeight, endHeight) <= 2 * flange.Height)
            return null;

        // The stored part frame is centered on the end section. The plane offset uses the start height.
        double endCenter = startHeight / 2 + offsets.Height;
        ModelVector3D y = local.Axes.SecondDirection;
        double dx = local.Origin.X - start.X - endCenter * y.X;
        double dy = local.Origin.Y - start.Y - endCenter * y.Y;
        double dz = local.Origin.Z - start.Z - endCenter * y.Z;
        if (!(double.Hypot(double.Hypot(dx, dy), dz) <= 0.001))
            return null;

        return new(startHeight, endHeight, web, flange.Height, flange.Width, endCenter - endHeight / 2);
    }

    internal static ModelRoundSection? ReadRound(ObjectRow part, PartAttrRow attributes, string parameters,
        IReadOnlySet<string>? roundBarProfileAliases = null)
    {
        if (part is { Type: 38, Subtype: 0 })
            return attributes is { ObjType: 38, FormType: 10 } && IsRoundBar(attributes.Profile, roundBarProfileAliases) &&
                ReadPositiveNumber(parameters.AsSpan(), out double extensionDiameter)
                ? new(extensionDiameter, 0) : null;

        if (part is { Type: 11, Subtype: 0 })
            return attributes is { ObjType: 11, FormType: 0, Profile: "D" } &&
                ReadPositiveNumber(parameters.AsSpan(), out double cutterDiameter)
                ? new(cutterDiameter, 0) : null;

        if (part is not { Type: 2, Subtype: 0 } || attributes.ObjType != 2)
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        if (IsRoundBar(attributes.Profile, roundBarProfileAliases) && attributes.FormType is 0 or 10 or 50 &&
            ReadPositiveNumber(values, out double diameter))
            return new(diameter, 0);

        if (attributes.Profile != "PD" || attributes.FormType is not (0 or 10))
            return null;

        int separator = values.IndexOf('*');
        if (separator < 0 || !ReadPositiveNumber(values[..separator], out diameter) ||
            !ReadPositiveNumber(values[(separator + 1)..], out double wall) || wall >= diameter / 2)
            return null;

        return HollowRound(diameter, wall);
    }

    internal static double? ReadRoundDepthOffset(PartAttrRow attributes, ModelRoundSection? section,
        PositioningRow? positioning, ModelPartFrame? frame, ModelPoint? start,
        IReadOnlySet<string>? roundBarProfileAliases = null)
    {
        if (section is not { InnerDiameter: 0 } || attributes is not { ObjType: 2, FormType: 50 } ||
            !IsRoundBar(attributes.Profile, roundBarProfileAliases) ||
            ReadSectionOffsets(positioning) is not { Plane: 0, Depth: 0, Start: 0, End: 0, Height: 0 } offsets ||
            offsets.Width == 0 || frame is not { } local || start is not { } anchor)
            return null;

        ModelVector3D x = local.Axes.FirstDirection, y = local.Axes.SecondDirection;
        var z = new ModelVector3D(x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X);
        double length = double.Hypot(double.Hypot(z.X, z.Y), z.Z);
        if (!(length > 0) || !double.IsFinite(length))
            return null;

        // K10 already includes the signed displacement from the K13 axis.
        double dx = local.Origin.X - anchor.X - z.X / length * offsets.Width;
        double dy = local.Origin.Y - anchor.Y - z.Y / length * offsets.Width;
        double dz = local.Origin.Z - anchor.Z - z.Z / length * offsets.Width;
        return double.Hypot(double.Hypot(dx, dy), dz) <= 0.001 ? offsets.Width : null;
    }

    internal static ModelRoundSection? ReadPolybeamRound(ObjectRow part, PartAttrRow attributes,
        string parameters, PositioningRow? positioning, IReadOnlySet<string>? roundBarProfileAliases = null)
    {
        if (part is not { Type: 2 or 11, Subtype: 2 } || attributes.ObjType != part.Type ||
            attributes.FormType != 4 ||
            ReadSectionOffsets(positioning) is not { Plane: 0, Depth: 0, Start: 0, End: 0, Height: 0, Width: 0 })
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        if (part.Type == 2 && IsRoundBar(attributes.Profile, roundBarProfileAliases))
            return ReadPositiveNumber(values, out double barDiameter) ? new(barDiameter, 0) : null;
        if (attributes.Profile != "O") return null;
        int separator = values.IndexOf('-');
        return separator >= 0 && ReadPositiveNumber(values[..separator], out double diameter) &&
            ReadPositiveNumber(values[(separator + 1)..], out double wall) ? HollowRound(diameter, wall) : null;
    }

    private static bool IsRoundBar(string? profile, IReadOnlySet<string>? aliases) =>
        profile is "D" || (profile is not (null or "O" or "PD") && aliases?.Contains(profile) == true);

    private static ModelRoundSection? HollowRound(double diameter, double wall)
    {
        double inner = diameter - 2 * wall;
        return inner > 0 && inner < diameter ? new(diameter, inner) : null;
    }

    internal static ModelAngleSection? ReadAngle(ObjectRow part, PartAttrRow attributes, string parameters)
    {
        if (part is not { Type: 2, Subtype: 0 } ||
            attributes is not { ObjType: 2, Profile: "L", FormType: 0 or 10 })
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        Span<Range> fields = stackalloc Range[4];
        int count = values.Split(fields, '*');
        if (count is not (2 or 3) || !ReadPositiveNumber(values[fields[0]], out double height) ||
            !ReadPositiveNumber(values[fields[count - 1]], out double thickness))
            return null;

        double width = height;
        if (count == 3 && !ReadPositiveNumber(values[fields[1]], out width))
            return null;

        return thickness < Math.Min(height, width) ? new(height, width, thickness) : null;
    }

    internal static ModelRectangularSection? ReadRectangle(ObjectRow part, PartAttrRow attributes, string parameters)
    {
        if (part is not { Type: 2 or 11, Subtype: 0 } || attributes.ObjType != part.Type)
            return null;

        bool flatBar = attributes.Profile == "PL" && (attributes.FormType is 0 or 10 ||
            part.Type == 2 && attributes.FormType == 30);
        bool numeric = attributes.Profile == "" && (part.Type == 11
            ? attributes.FormType == 0
            : attributes.FormType is 0 or 10 or 30 or 40 or 50 or 70);
        if (!flatBar && !numeric)
            return null;

        // PL uses the larger dimension as height. Numeric sections store dimensions in axis order.
        bool stripFooting = part.Type == 2 && HasStripFootingProfile(attributes, parameters);
        bool allowX = part.Type == 2 && (attributes.FormType == 0 || flatBar && attributes.FormType == 10 || stripFooting);
        var section = ReadRectangleDimensions(parameters.AsSpan(), allowX);
        if (stripFooting && section is { } stripSection && stripSection.Height != stripSection.Width)
            return null;
        return flatBar && section is { } dimensions
            ? new(Math.Max(dimensions.Height, dimensions.Width), Math.Min(dimensions.Height, dimensions.Width))
            : section;
    }

    internal static ModelTaperedRectangularSection? ReadTaperedRectangle(ObjectRow part, PartAttrRow attributes,
        string parameters)
    {
        if (part is not { Type: 11, Subtype: 0 } || attributes is not { ObjType: 11, FormType: 60, Profile: "PRMD" })
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        int separator = values.IndexOf('-');
        return separator >= 0 &&
            ReadRectangleDimensions(values[..separator], allowX: false) is { } start &&
            ReadRectangleDimensions(values[(separator + 1)..], allowX: false) is { } end ? new(start, end) : null;
    }

    internal static (ModelRectangularSection? Section, ModelPolybeamRectangularPlacement? Placement)
        ReadPolybeamRectangle(ObjectRow part, PartAttrRow attributes, string parameters, ModelPolybeamPath? path,
            ModelPartFrame? frame, PositioningRow? positioning)
    {
        const double directionTolerance = 1e-8;
        const double frameTolerance = 0.001;
        if (part is not { Type: 2, Subtype: 2 } || attributes is not { ObjType: 2, Profile: "", FormType: 44 or 74 } ||
            path is not { Vertices.Count: 2, Arc.Normal: var normal } ||
            Math.Abs(normal.X) > directionTolerance || Math.Abs(normal.Y) > directionTolerance || normal.Z <= 0 ||
            frame is not { Origin: var frameOrigin, Axes.SecondDirection: var vertical } ||
            Math.Abs(vertical.X) > directionTolerance || Math.Abs(vertical.Y) > directionTolerance ||
            Math.Abs(vertical.Z - 1) > directionTolerance ||
            ReadSectionOffsets(positioning) is not { Plane: 1 or 2, Depth: 0 or 1 or 2,
                Start: 0, End: 0, Height: 0, Width: 0 } offsets ||
            ReadRectangleDimensions(parameters.AsSpan(), allowX: false) is not { } section)
            return default;

        double height = CenterOffset(offsets.Plane, section.Height, 0);
        double radial = CenterOffset(offsets.Depth, section.Width, 0);
        if (Math.Abs((frameOrigin.Z - path.Vertices[0].Z) - height) > frameTolerance ||
            !(path.Arc.Radius + radial > section.Width / 2))
            return default;
        return (section, new(height, radial));
    }

    internal static ModelRectangularSection? ReadCenteredPolybeamRectangle(ObjectRow part, PartAttrRow attributes,
        string parameters, ModelPolybeamPath? path, ModelPartFrame? frame, PositioningRow? positioning)
    {
        const double directionTolerance = 1e-8;
        const double frameTolerance = 0.001;
        if (part is not { Type: 2, Subtype: 2 } || attributes is not { ObjType: 2, Profile: "", FormType: 4 } ||
            path is not { Vertices: [var start, var bendStart, _, _], Arc.StartVertexIndex: 1 } ||
            frame is not { Origin: var origin } local || !HasUnshiftedSectionPosition(positioning) ||
            ReadRectangleDimensions(parameters.AsSpan(), allowX: false) is not { } section ||
            !(path.Arc.Radius > section.Width / 2))
            return null;

        var leg = new ModelVector3D(bendStart.X - start.X, bendStart.Y - start.Y, bendStart.Z - start.Z);
        // The saved height axis is perpendicular to the bend and K10 anchors the first leg.
        return leg.Unit() is { } direction && local.Axes.FirstDirection.Unit() is { } storedDirection &&
            local.Axes.SecondDirection.Unit() is { } storedHeight &&
            direction.Dot(storedDirection) >= 1 - directionTolerance &&
            Math.Abs(storedHeight.Dot(path.Arc.Normal)) >= 1 - directionTolerance &&
            double.Hypot(double.Hypot(start.X - origin.X, start.Y - origin.Y), start.Z - origin.Z) <= frameTolerance
                ? section : null;
    }

    internal static ModelAngleSectionPlacement? ReadAnglePlacement(PositioningRow? positioning, bool allowExtendedEnds = false)
    {
        if (ReadSectionOffsets(positioning) is not { Plane: 1, Depth: 1 } offsets ||
            (!allowExtendedEnds && (offsets.Start < 0 || offsets.End > 0)))
            return null;
        return new(offsets.Start, offsets.End, offsets.Height, offsets.Width);
    }

    internal static bool HasUnshiftedSectionPosition(PositioningRow? positioning) =>
        ReadSectionOffsets(positioning) is { Plane: 0, Depth: 0, Start: 0, End: 0, Height: 0, Width: 0 };

    internal static bool HasCatalogShapeDepthTwoPosition(PositioningRow? positioning) =>
        ReadSectionOffsets(positioning) is { Plane: 0, Depth: 2, Start: 0, End: 0, Height: 0, Width: 0 };

    internal static (double HeightFactor, double WidthFactor)? ReadCatalogOutlinePosition(
        ObjectRow part, PartAttrRow attributes, PositioningRow? positioning)
    {
        if (part is not { Type: 2, Subtype: 0 } ||
            ReadSectionOffsets(positioning) is not { Start: 0, End: 0, Height: 0, Width: 0 } offsets)
            return null;
        if (attributes is { ObjType: 2, Profile: "", FormType: 10 } && offsets is { Plane: 0, Depth: 0 })
            return (0, 0);
        return attributes is { ObjType: 2, Profile: "P", FormType: 60 } && offsets is { Plane: 1, Depth: 0 or 1 }
            ? (0.5, offsets.Depth / 2.0) : null;
    }

    internal static ModelISectionPlacement? ReadISectionPlacement(ObjectRow part, PositioningRow? positioning)
    {
        if (part is not { Type: 2, Subtype: 0 } ||
            ReadSectionOffsets(positioning) is not { Start: 0, End: 0, Height: 0, Width: 0 } offsets)
            return null;

        return (offsets.Plane, offsets.Depth) switch
        {
            (0, 0) => new(0, 0),
            (0, 1) => new(0, 0.5),
            (1, 0) => new(0.5, 0),
            (1, 1) => new(0.5, 0.5),
            (1, 2) => new(0.5, -0.5),
            (2, 0) => new(-0.5, 0),
            _ => null,
        };
    }

    internal static ModelRectangularSectionPlacement? ReadRectanglePlacement(
        ModelRectangularSection section, ObjectRow part, PartAttrRow attributes, string parameters, PositioningRow? positioning,
        ModelPartFrame? frame, ModelPoint? start, ModelPoint? end)
    {
        if (ReadSectionOffsets(positioning) is not { Plane: 0 or 1 or 2, Depth: 0 or 1 or 2 } offsets)
            return null;

        bool flatBar = attributes.Profile == "PL";
        if (part.Type == 11)
        {
            bool supported = flatBar
                ? offsets is { Start: 0, End: 0 } and ({ Plane: 0, Depth: 0 } or { Plane: 1 or 2, Depth: 1 })
                : offsets is { Plane: 0, Depth: 2, Start: >= 0, End: <= 0 };
            if (!supported || offsets is not { Height: 0, Width: 0 })
                return null;
        }
        else if (flatBar && attributes.FormType == 30)
        {
            if (offsets is not { Plane: 0, Depth: 0, Start: 0, End: 0, Width: 0 })
                return null;
        }
        else if (flatBar && offsets.Depth == 0)
        {
            // A centered PL section stores the K10 origin at the K13 start point.
            if (offsets is not { Plane: 0, Start: 0, End: 0, Height: 0, Width: 0 } ||
                frame is not { Origin: var origin } || start is not { } point ||
                !(double.Hypot(double.Hypot(origin.X - point.X, origin.Y - point.Y), origin.Z - point.Z) <= 0.001))
                return null;
        }
        else if (!flatBar && (offsets.Start != 0 || offsets.End != 0))
            return null;

        var placement = new ModelRectangularSectionPlacement(offsets.Start, offsets.End,
            CenterOffset(offsets.Plane, section.Height, offsets.Height),
            CenterOffset(offsets.Depth, section.Width, offsets.Width));
        bool pileCap = flatBar && attributes.FormType == 30;
        bool stripFooting = HasStripFootingProfile(attributes, parameters);
        if (stripFooting && offsets is not { Plane: 2, Height: 0 })
            return null;
        if ((pileCap || stripFooting) && !StraightMemberFrameReader.ConfirmsRectanglePlacement(frame, start, end, placement))
            return null;

        return placement;
    }

    internal static ModelParametricProfile? ReadParametricProfile(ObjectRow part, PartAttrRow attributes, string parameters) =>
        part is { Type: 2, Subtype: 0 } && attributes is { ObjType: 2, Profile: { } prefix }
            ? ParametricProfileReader.Read(prefix, parameters)
            : null;

    // The section envelope takes the place of the rectangle; the reader confirms the result against K10.
    internal static ModelRectangularSectionPlacement? ReadParametricProfilePlacement(ModelParametricProfile profile,
        PositioningRow? positioning) =>
        ReadSectionOffsets(positioning) is { Plane: 0 or 1 or 2, Depth: 0 or 1 or 2, Start: 0, End: 0 } offsets
            ? new(0, 0, CenterOffset(offsets.Plane, profile.Dimensions.Height, offsets.Height),
                CenterOffset(offsets.Depth, profile.Dimensions.Width, offsets.Width))
            : null;

    private static bool HasStripFootingProfile(PartAttrRow attributes, string parameters) =>
        attributes is { Profile: "", FormType: 40 } && parameters.Contains('X');

    private static double CenterOffset(int mode, double dimension, double offset) => mode switch
    {
        1 => dimension / 2 + offset,
        2 => -(dimension / 2 + offset),
        _ => offset,
    };

    internal static ModelRectangularSection? ReadRectangleDimensions(ReadOnlySpan<char> values, bool allowX)
    {
        int separator = values.IndexOf('*');
        if (separator < 0 && allowX)
            separator = values.IndexOf('X');
        return separator >= 0 && ReadPositiveNumber(values[..separator], out double height) &&
            ReadPositiveNumber(values[(separator + 1)..], out double width) ? new(height, width) : null;
    }

    internal static ModelChannelSectionPlacement? ReadChannelPlacement(
        ObjectRow part, PartAttrRow attributes, string parameters, PositioningRow? positioning)
    {
        if (part is not { Type: 2, Subtype: 0 } ||
            ReadSectionOffsets(positioning) is not { Depth: 1, Start: 0, End: 0, Height: 0, Width: 0 } offsets)
            return null;

        if (attributes is { ObjType: 2, Profile: "MC", FormType: 0 } && parameters.Length > 0 && offsets.Plane == 2)
            return new(-0.5);

        if (attributes is not { ObjType: 2, Profile: "UPE", FormType: 0 or 10 } ||
            !ReadPositiveNumber(parameters.AsSpan(), out _))
            return null;

        return offsets.Plane switch
        {
            0 => new(0),
            1 => new(0.5),
            2 => new(-0.5),
            _ => null,
        };
    }

    private static SectionOffsets? ReadSectionOffsets(PositioningRow? positioning)
    {
        if (positioning is not { Field8: 0, Field12: 0, Field20: 0, Field24: 0, Field36: 0, Field40: 0 } row)
            return null;

        return float.IsFinite(row.Field4) && float.IsFinite(row.Field16) &&
            float.IsFinite(row.PlaneOffset) && float.IsFinite(row.DepthOffset)
            ? new(row.PlaneCode, row.DepthCode, row.Field4, row.Field16, row.PlaneOffset, row.DepthOffset)
            : null;
    }

    private readonly record struct SectionOffsets(int Plane, int Depth, double Start, double End, double Height, double Width);

    internal static bool ReadPositiveNumber(ReadOnlySpan<char> value, out double number) =>
        double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) &&
        double.IsFinite(number) && number > 0;
}
