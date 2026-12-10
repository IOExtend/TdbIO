namespace TdbIO.Internal;

// Builds cross sections from the documented parametric name forms. Only forms whose every dimension has a clear role
// are accepted; tapered and other variants stay unsupported.
internal static class ParametricProfileReader
{
    internal static ModelParametricProfile? Read(string prefix, ReadOnlySpan<char> parameters)
    {
        parameters = parameters.Trim();
        return prefix switch
        {
            "HI" => ReadWeldedI(parameters),
            "T" => ReadT(parameters),
            "Z" => ReadThinWalled(parameters, ModelParametricProfileFamily.Z, "Z"),
            "C" => ReadThinWalled(parameters, ModelParametricProfileFamily.C, "C"),
            _ => null,
        };
    }

    // HIh-s-t*b and HIh-s-t1*b1-t2*b2. The first flange is the top flange.
    private static ModelParametricProfile? ReadWeldedI(ReadOnlySpan<char> parameters)
    {
        Span<Range> fields = stackalloc Range[5];
        int count = parameters.Split(fields, '-');
        if (count is not (3 or 4) ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[0]], out double h) ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[1]], out double s) ||
            ParametricSectionReader.ReadRectangleDimensions(parameters[fields[2]], allowX: false) is not { } top)
            return null;

        var bottom = count == 4 ? ParametricSectionReader.ReadRectangleDimensions(parameters[fields[3]], allowX: false) : top;
        if (bottom is not { } lower)
            return null;

        double t1 = top.Height, b1 = top.Width, t2 = lower.Height, b2 = lower.Width;
        if (!(h > t1 + t2) || !(s < Math.Min(b1, b2)))
            return null;

        double y0 = -h / 2, y1 = y0 + t2, y3 = h / 2, y2 = y3 - t1;
        double w = s / 2;
        ProfileCatalogPoint[] boundary =
        [
            new(-b2 / 2, y0), new(b2 / 2, y0), new(b2 / 2, y1), new(w, y1), new(w, y2), new(b1 / 2, y2),
            new(b1 / 2, y3), new(-b1 / 2, y3), new(-b1 / 2, y2), new(-w, y2), new(-w, y1), new(-b2 / 2, y1),
        ];
        double[] values = count == 3 ? [h, s, t1, b1] : [h, s, t1, b1, t2, b2];
        return Create(ModelParametricProfileFamily.WeldedI, "HI", values, h, Math.Max(b1, b2), boundary);
    }

    // Th-s-t-b with the flange at the top.
    private static ModelParametricProfile? ReadT(ReadOnlySpan<char> parameters)
    {
        Span<Range> fields = stackalloc Range[5];
        if (parameters.Split(fields, '-') != 4 ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[0]], out double h) ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[1]], out double s) ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[2]], out double t) ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[3]], out double b) ||
            !(h > t) || !(b > s))
            return null;

        double y0 = -h / 2, y2 = h / 2, y1 = y2 - t;
        ProfileCatalogPoint[] boundary =
        [
            new(-s / 2, y0), new(s / 2, y0), new(s / 2, y1), new(b / 2, y1),
            new(b / 2, y2), new(-b / 2, y2), new(-b / 2, y1), new(-s / 2, y1),
        ];
        return Create(ModelParametricProfileFamily.T, "T", [h, s, t, b], h, b, boundary);
    }

    // Ch*b*t and Zh*b*t: one wall thickness, b measured from the outside of the web.
    private static ModelParametricProfile? ReadThinWalled(ReadOnlySpan<char> parameters,
        ModelParametricProfileFamily family, string prefix)
    {
        Span<Range> fields = stackalloc Range[4];
        if (parameters.Split(fields, '*') != 3 ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[0]], out double h) ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[1]], out double b) ||
            !ParametricSectionReader.ReadPositiveNumber(parameters[fields[2]], out double t) ||
            !(h > 2 * t) || !(b > t))
            return null;

        double y0 = -h / 2, y1 = y0 + t, y3 = h / 2, y2 = y3 - t;
        if (family == ModelParametricProfileFamily.C)
        {
            double x0 = -b / 2, x1 = x0 + t, x2 = b / 2;
            ProfileCatalogPoint[] channel =
            [
                new(x0, y0), new(x2, y0), new(x2, y1), new(x1, y1), new(x1, y2), new(x2, y2), new(x2, y3), new(x0, y3),
            ];
            return Create(family, prefix, [h, b, t], h, b, channel);
        }

        // The web is centred; the bottom flange runs toward positive X and the top flange toward negative X.
        double w = t / 2, reach = b - w;
        ProfileCatalogPoint[] zed =
        [
            new(-w, y0), new(reach, y0), new(reach, y1), new(w, y1),
            new(w, y3), new(-reach, y3), new(-reach, y2), new(-w, y2),
        ];
        return Create(family, prefix, [h, b, t], h, 2 * reach, zed);
    }

    private static ModelParametricProfile? Create(ModelParametricProfileFamily family, string prefix, double[] values,
        double height, double width, ProfileCatalogPoint[] boundary) =>
        boundary.All(point => double.IsFinite(point.X) && double.IsFinite(point.Y))
            ? new(family, prefix, values, new(new(height, width), boundary, [], null))
            : null;
}
