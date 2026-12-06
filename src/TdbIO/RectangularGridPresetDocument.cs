using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A saved rectangular grid property file (.grd).</summary>
public sealed class RectangularGridPresetDocument : TdbDocument
{
    private const string LegacyPrefix = "dia_grid_dialog.";

    private RectangularGridPresetDocument(string encodingName, Dictionary<string, string> settings)
        : base(TdbFileKind.RectangularGridPreset, [])
    {
        EncodingName = encodingName;
        Settings = new ReadOnlyDictionary<string, string>(settings);
        if (settings.TryGetValue("Type", out string? type) && type != "0")
            throw new NotSupportedException("Only rectangular grid presets (Type 0) are supported.");

        Name = ReadText("Name");
        IsMagnetic = ReadSwitch("Magnetic");
        MagneticEnabled = ReadSwitch("MagneticEnabled");
        double? x = ReadNumber("x0"), y = ReadNumber("y0"), z = ReadNumber("z0");
        if (x is double px && y is double py && z is double pz)
            Origin = new(px, py, pz);

        double? leftX = ReadNumber("xleft"), rightX = ReadNumber("xright");
        double? leftY = ReadNumber("yleft"), rightY = ReadNumber("yright");
        double? leftZ = ReadNumber("zleft"), rightZ = ReadNumber("zright");
        if (leftX is double lx && rightX is double rx && leftY is double ly && rightY is double ry &&
            leftZ is double lz && rightZ is double rz)
            Extensions = new(lx, rx, ly, ry, lz, rz);

        CoordinateX = ReadText("xcoord") ?? throw Missing("xcoord");
        CoordinateY = ReadText("ycoord") ?? throw Missing("ycoord");
        CoordinateZ = ReadText("zcoord") ?? throw Missing("zcoord");
        LabelX = ReadText("xtext") ?? "";
        LabelY = ReadText("ytext") ?? "";
        LabelZ = ReadText("ztext") ?? "";
    }

    /// <summary>The encoding used to read the file.</summary>
    public string EncodingName { get; }
    /// <summary>The saved name of the grid, when supplied by the preset.</summary>
    public string? Name { get; }
    /// <summary>The preset's magnetism value, when supplied.</summary>
    public bool? IsMagnetic { get; }
    /// <summary>The saved switch for applying the magnetism setting, when supplied.</summary>
    public bool? MagneticEnabled { get; }
    /// <summary>The complete saved origin in millimetres, when supplied.</summary>
    public ModelVector3D? Origin { get; }
    /// <summary>The six saved extensions in millimetres, when all are supplied.</summary>
    public RectangularGridExtensions? Extensions { get; }
    /// <summary>The stored X coordinate expression.</summary>
    public string CoordinateX { get; }
    /// <summary>The stored Y coordinate expression.</summary>
    public string CoordinateY { get; }
    /// <summary>The stored Z coordinate expression.</summary>
    public string CoordinateZ { get; }
    /// <summary>The stored X labels.</summary>
    public string LabelX { get; }
    /// <summary>The stored Y labels.</summary>
    public string LabelY { get; }
    /// <summary>The saved Z labels.</summary>
    public string LabelZ { get; }
    /// <summary>All saved value tokens, keyed by field name without the common legacy prefix.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; }

    /// <summary>Expands the saved positions and their labels on one axis in definition order.</summary>
    /// <remarks>X and Y use cumulative distances. Z uses the stored elevations from the origin.</remarks>
    public IEnumerable<GridAxisPosition> GetAxisPositions(GridAxis axis) => axis switch
    {
        GridAxis.X => GridDefinitionRow.ExpandAxis(CoordinateX, LabelX, axis),
        GridAxis.Y => GridDefinitionRow.ExpandAxis(CoordinateY, LabelY, axis),
        GridAxis.Z => GridDefinitionRow.ExpandAxis(CoordinateZ, LabelZ, axis),
        _ => throw new ArgumentOutOfRangeException(nameof(axis)),
    };

    internal static bool HasHeader(ReadOnlySpan<byte> data)
    {
        var head = data.StartsWith(Utf8Bom) ? data[3..] : data;
        head = head.TrimStart(" \t\r\n"u8);
        if (head.StartsWith("dia_grid_dialog.xcoord "u8) || head.StartsWith("dia_grid_dialog.xcoord\t"u8))
            return true;
        if (!head.StartsWith("encoding "u8)) return false;
        var layout = AfterLine(head);
        var coordinates = AfterLine(layout);
        return layout.StartsWith("Type "u8) && (coordinates.StartsWith("xcoord "u8) || coordinates.StartsWith("xcoord\t"u8));
    }

    internal static RectangularGridPresetDocument Create(byte[] data, Encoding? encoding)
    {
        ReadOnlySpan<byte> head = data.AsSpan().TrimStart(" \t\r\n"u8);
        if (encoding is null && head.StartsWith("encoding "u8))
        {
            int end = head.IndexOfAny((byte)'\r', (byte)'\n');
            if (end < 0 || !int.TryParse(Encoding.ASCII.GetString(head[9..end].Trim(" \t"u8)),
                NumberStyles.None, CultureInfo.InvariantCulture, out int codePage) || codePage is <= 0 or > ushort.MaxValue)
                throw FormatError.At("invalid grid preset encoding", 0);

            encoding = codePage switch
            {
                65001 => new UTF8Encoding(false, true),
                20127 => TextDecoding.StrictAscii,
                _ => CodePagesEncodingProvider.Instance.GetEncoding(codePage,
                    EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
            };
            if (encoding is null || !encoding.IsSingleByte && codePage != 65001)
                throw new NotSupportedException($"Grid preset code page {codePage} is not supported.");
        }

        string text = TextDecoding.Decode(data, encoding, out string encodingName);
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StringReader(text);
        for (int lineNumber = 1; reader.ReadLine() is { } line; lineNumber++)
        {
            line = line.Trim();
            if (line.Length == 0) continue;
            int split = line.AsSpan().IndexOfAny(' ', '\t');
            if (split <= 0 || split == line.Length - 1)
                throw new InvalidDataException($"Invalid grid preset field on line {lineNumber}.");
            string key = line[..split];
            if (key.StartsWith(LegacyPrefix, StringComparison.Ordinal)) key = key[LegacyPrefix.Length..];
            if (key.Length == 0 || !settings.TryAdd(key, line[(split + 1)..].TrimStart()))
                throw new InvalidDataException($"Empty or repeated grid preset field on line {lineNumber}.");
        }
        return new(encodingName, settings);
    }

    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    private static ReadOnlySpan<byte> AfterLine(ReadOnlySpan<byte> bytes)
    {
        int end = bytes.IndexOfAny((byte)'\r', (byte)'\n');
        return end < 0 ? [] : bytes[(end + 1)..].TrimStart(" \t\r\n"u8);
    }

    private string? ReadText(string key)
    {
        if (!Settings.TryGetValue(key, out string? value)) return null;
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
            throw new InvalidDataException($"Grid preset field '{key}' must be quoted.");
        return value[1..^1];
    }

    private double? ReadNumber(string key)
    {
        if (!Settings.TryGetValue(key, out string? value)) return null;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) || !double.IsFinite(result))
            throw new InvalidDataException($"Grid preset field '{key}' must be finite.");
        return result;
    }

    private bool? ReadSwitch(string key) => Settings.GetValueOrDefault(key) switch
    {
        null => null,
        "0" => false,
        "1" => true,
        _ => throw new InvalidDataException($"Grid preset field '{key}' must be 0 or 1."),
    };

    private static InvalidDataException Missing(string key) => new($"Missing grid preset field '{key}'.");
}
