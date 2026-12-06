using System.Buffers.Binary;
using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class LegacyReferenceCacheTests
{
    [Fact]
    public void ReadsSavedLayersMaterialsAndInstancesByTheirKeys()
    {
        using var layersFile = new MemoryStream(Gzip(Concat(Layer(8, "Outline", 1), Layer(3, "Слой 🟦", 2))));
        using var materialsFile = new MemoryStream(Gzip(Record(5, Concat([17, 89, 166, 240], new byte[25]))));
        using var instancesFile = new MemoryStream(Gzip(Concat(Instance(8), Instance(3))));

        Assert.Equal(TdbFileKind.LegacyReferenceLayers, TdbFile.DetectKind(layersFile, "LAYERS.TSFODAT"));
        Assert.Equal(TdbFileKind.LegacyReferenceMaterials, TdbFile.DetectKind(materialsFile, "materials.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceInstances, TdbFile.DetectKind(instancesFile, "instances.tsfodat"));
        var layers = Assert.IsType<LegacyReferenceLayersDocument>(TdbFile.Open(layersFile, "layers.tsfodat"));
        var materials = Assert.IsType<LegacyReferenceMaterialsDocument>(TdbFile.Open(materialsFile, "materials.tsfodat"));
        var instances = Assert.IsType<LegacyReferenceInstancesDocument>(TdbFile.Open(instancesFile, "instances.tsfodat"));

        Assert.Equal(new LegacyReferenceLayer(8, "Outline", 1), layers.Layers[0]);
        Assert.Equal(new LegacyReferenceLayer(3, "Слой 🟦", 2), layers.Layers[1]);
        Assert.Equal(new LegacyReferenceMaterial(5, new TrimBimColor(17, 89, 166, 240)), Assert.Single(materials.Materials));
        Assert.Equal(new LegacyReferenceInstance(0, 5, 8, 25, new(1.25, -7.5, 13), new(0, 1, 0),
            new(-1, 0, 0), new(0, 0, 1)), instances.Instances[0]);
        Assert.Equal(instances.Instances[0] with { LayerId = 3 }, instances.Instances[1]);
    }

    [Fact]
    public void AcceptsAnEmptyNamedCacheTableAndRequiresTheExactBasename()
    {
        using var file = new MemoryStream(Gzip([]));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(file, "defs.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceLayers, TdbFile.DetectKind(file, "layers.tsfodat"));
        Assert.Empty(Assert.IsType<LegacyReferenceLayersDocument>(TdbFile.Open(file, "layers.tsfodat")).Layers);
    }

    [Fact]
    public void DoesNotStealExistingGzipSignatures()
    {
        using var file = new MemoryStream(Gzip(Ascii("!Guid mapping for ")));
        Assert.Equal(TdbFileKind.GuidMapper, TdbFile.DetectKind(file, "layers.tsfodat"));
    }

    [Fact]
    public void RejectsBadLayerLengthsAndDuplicateLayerIds()
    {
        using var malformed = new MemoryStream(Gzip(Record(1, Concat(Le32(int.MaxValue), Le32(1)))));
        using var duplicate = new MemoryStream(Gzip(Concat(Layer(1, "Upper", 1), Layer(1, "Lower", 1))));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(malformed, "layers.tsfodat"));
        Assert.Contains("layer name length", Assert.Throws<InvalidDataException>(() => TdbFile.Open(malformed, "layers.tsfodat")).Message);
        Assert.Contains("Duplicate", Assert.Throws<InvalidDataException>(() => TdbFile.Open(duplicate, "layers.tsfodat")).Message);
    }

    [Fact]
    public void RejectsCutInstancesAndNonFiniteAxes()
    {
        byte[] invalid = Instance(8);
        BinaryPrimitives.WriteDoubleLittleEndian(invalid.AsSpan(8 + 36), double.NaN);
        using var malformed = new MemoryStream(Gzip(invalid));
        using var cut = new MemoryStream(Gzip(Instance(8)[..^1]));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(cut, "instances.tsfodat"));
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(malformed, "instances.tsfodat"));
        Assert.Equal(44L, error.Data["Offset"]);
        Assert.Contains("record runs past the end", Assert.Throws<InvalidDataException>(() => TdbFile.Open(cut, "instances.tsfodat")).Message);
    }

    private static byte[] Layer(uint id, string name, uint state)
        => Record(id, Concat(Le32(name.Length), Encoding.Unicode.GetBytes(name), Le32(state)));

    private static byte[] Instance(uint layerId)
    {
        var body = new byte[120];
        Concat(Le32(5), Le32(layerId), Le32(25)).CopyTo(body, 0);
        double[] xyzAndAxes = [1.25, -7.5, 13, 0, 1, 0, -1, 0, 0, 0, 0, 1];
        for (int i = 0; i < xyzAndAxes.Length; i++)
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(12 + i * 8), xyzAndAxes[i]);
        return Record(0, body);
    }

    private static byte[] Record(uint id, byte[] body)
        => Concat(Le32(id), Le32(body.Length), body);
}
