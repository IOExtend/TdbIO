using System.Text.Json;

namespace TdbIO.Internal;

internal static class BoltAssemblyExportReader
{
    internal static (List<BoltAssemblyCatalogEntry> Assemblies, List<BoltCatalogElement> Elements) Read(Stream stream)
    {
        byte[] bytes = InputReader.ReadAll(stream, TdbFile.TextMaxLength, [], "text length limit");
        string text = TextDecoding.Decode(bytes, null, out _);
        try
        {
            using var doc = JsonDocument.Parse(text);
            var assemblies = new List<BoltAssemblyCatalogEntry>();
            foreach (var item in ReadArray(doc.RootElement, "BoltAssemblies"))
            {
                string row = $"BoltAssemblies[{assemblies.Count}]";
                assemblies.Add(new(ReadString(item, row, "ass_din"), ReadString(item, row, "din"),
                    ReadString(item, row, "screw_din"), ReadString(item, row, "nut1_din"), ReadString(item, row, "nut2_din"),
                    ReadString(item, row, "washer1_din"), ReadString(item, row, "washer2_din"), ReadString(item, row, "washer3_din"),
                    ReadString(item, row, "short_name"), ReadString(item, row, "grade"), ReadString(item, row, "material"),
                    ReadString(item, row, "surf_finish"), ReadString(item, row, "prod_grade"), ReadNumber(item, row, "add_dist")));
            }

            var elements = new List<BoltCatalogElement>();
            foreach (var item in ReadArray(doc.RootElement, "Bolts"))
            {
                string row = $"Bolts[{elements.Count}]";
                double diameter = ReadNumber(item, row, "diameter");
                double length = ReadNumber(item, row, "length");
                if (diameter <= 0 || length < 0)
                    throw new InvalidDataException($"Invalid bolt catalog dimensions at {row}.");

                var parameters = new BoltCatalogParameters(ReadNumber(item, row, "p1"), ReadNumber(item, row, "p2"),
                    ReadNumber(item, row, "p3"), ReadNumber(item, row, "p4"), ReadNumber(item, row, "p5"), ReadNumber(item, row, "p6"));
                elements.Add(new(ReadString(item, row, "name"), ReadString(item, row, "din"), diameter, length,
                    ReadType(item, row), ReadNumber(item, row, "weight"), parameters));
            }
            return (assemblies, elements);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"Invalid bolt catalog JSON at line {error.LineNumber + 1}, byte {error.BytePositionInLine}.", error);
        }
    }

    private static JsonElement.ArrayEnumerator ReadArray(JsonElement root, string name) =>
        ReadProperty(root, "$", name, JsonValueKind.Array).EnumerateArray();

    private static string ReadString(JsonElement item, string row, string name) =>
        ReadProperty(item, row, name, JsonValueKind.String).GetString()!;

    private static double ReadNumber(JsonElement item, string row, string name)
    {
        if (ReadProperty(item, row, name, JsonValueKind.Number).TryGetDouble(out double value) && double.IsFinite(value))
            return value;
        throw new InvalidDataException($"Invalid number at {row}.{name}.");
    }

    private static int ReadType(JsonElement item, string row)
    {
        if (ReadProperty(item, row, "type", JsonValueKind.Number).TryGetInt32(out int value)) return value;
        throw new InvalidDataException($"Invalid integer at {row}.type.");
    }

    private static JsonElement ReadProperty(JsonElement item, string row, string name, JsonValueKind kind)
    {
        if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == kind)
            return value;
        throw new InvalidDataException($"Expected {kind} at {row}.{name}.");
    }
}
