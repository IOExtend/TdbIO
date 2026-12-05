using System.Text;
using Xunit;

namespace TdbIO.Tests;

public class BoltAssemblyCatalogTests
{
    private const string Assembly = """
        {"ass_din":"ASSEMBLY-A","din":"ROW-A","screw_din":"SCREW-A","nut1_din":"NUT-A","nut2_din":"",
         "washer1_din":"WASHER-A","washer2_din":"","washer3_din":"","short_name":"Métrique","grade":"A",
         "material":"Steel","surf_finish":"Plain","prod_grade":"","add_dist":3.5}
        """;

    [Fact]
    public void FollowsTheAssemblyToItsScrewStandardAndKeepsEveryMatchingLength()
    {
        using var stream = Open(Assembly, string.Join(',', Element("LONG", "SCREW-A", 13.1, 60, 1),
            Element("NUT", "SCREW-A", 13.1, 0, 101), Element("OTHER", "ASSEMBLY-A", 13.1, 70, 1),
            Element("SHORT", "SCREW-A", 13.1, 40, 1), Element("WIDE", "SCREW-A", 14, 60, 1)));
        var catalog = BoltAssemblyCatalog.Read(stream);

        var assembly = Assert.Single(catalog.Assemblies);
        Assert.Equal("Métrique", assembly.ShortName);
        Assert.Equal("NUT-A", assembly.Nut1Standard);
        Assert.Equal(3.5, assembly.AdditionalDistance);
        Assert.Equal(5, catalog.Elements.Count);
        Assert.Equal(new BoltCatalogParameters(1, 2, 3, 4, 5, 6), catalog.Elements[0].Parameters);
        Assert.Equal([60, 40], catalog.FindScrews(Attributes("ASSEMBLY-A")).Select(row => row.Length));
        Assert.Empty(catalog.FindScrews(Attributes("assembly-a")));
        Assert.Empty(catalog.FindScrews(Attributes("ROW-A")));
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void DoesNotChooseAnAmbiguousAssemblyDefinition()
    {
        using var stream = Open($"{Assembly},{Assembly}", Element("LONG", "SCREW-A", 13.1, 60, 1));

        var catalog = BoltAssemblyCatalog.Read(stream);
        var attributes = Attributes("ASSEMBLY-A") with { Field280 = 60 };
        Assert.Empty(catalog.FindScrews(attributes));
        Assert.Null(catalog.FindScrewAtStoredLength(attributes));
    }

    [Fact]
    public void FindsTheStoredLengthAtModelPrecisionWithinTheResolvedAssembly()
    {
        using var stream = Open(Assembly, string.Join(',', Element("LONG", "SCREW-A", 13.1, 60, 1),
            Element("OTHER", "ASSEMBLY-A", 13.1, 48.1, 1), Element("MATCH", "SCREW-A", 13.1, 48.1, 1),
            Element("TOO-WIDE", "SCREW-A", 14, 48.1, 1)));
        var catalog = BoltAssemblyCatalog.Read(stream);
        var attributes = Attributes("ASSEMBLY-A") with { Field280 = 48.1f };

        Assert.Equal("MATCH", catalog.FindScrewAtStoredLength(attributes)?.Name);
        Assert.Null(catalog.FindScrewAtStoredLength(attributes with { Field280 = 48 }));
        Assert.Null(catalog.FindScrewAtStoredLength(attributes with { Field280 = 0 }));
        Assert.Null(catalog.FindScrewAtStoredLength(attributes with { Field280 = float.PositiveInfinity }));
    }

    [Fact]
    public void LeavesDuplicateStoredLengthsUnresolved()
    {
        using var stream = Open(Assembly, string.Join(',', Element("FIRST", "SCREW-A", 13.1, 48.1, 1),
            Element("SECOND", "SCREW-A", 13.1, 48.1000001, 1)));
        var catalog = BoltAssemblyCatalog.Read(stream);
        var attributes = Attributes("ASSEMBLY-A") with { Field280 = 48.1f };

        Assert.Equal(2, catalog.FindScrews(attributes).Count());
        Assert.Null(catalog.FindScrewAtStoredLength(attributes));
    }

    [Theory]
    [InlineData("{}", "$.BoltAssemblies")]
    [InlineData("{\"diameter\":1,\"length\":-1}", "Bolts[0]")]
    [InlineData("{\"diameter\":1e999,\"length\":10}", "Bolts[0].diameter")]
    public void ReportsMalformedCatalogInput(string json, string path)
    {
        using var stream = path.StartsWith('$') ? new MemoryStream(Encoding.UTF8.GetBytes(json)) : Open(Assembly, json);

        var error = Assert.Throws<InvalidDataException>(() => BoltAssemblyCatalog.Read(stream));

        Assert.Contains(path, error.Message, StringComparison.Ordinal);
    }

    private static BoltAttrRow Attributes(string standard) => new(1, 3, "", "", standard, 13.1f);

    private static string Element(string name, string standard, double diameter, double length, int type) =>
        FormattableString.Invariant($$"""
            {"name":"{{name}}","din":"{{standard}}","diameter":{{diameter}},"length":{{length}},"type":{{type}},
             "weight":0.125,"p1":1,"p2":2,"p3":3,"p4":4,"p5":5,"p6":6}
            """);

    private static MemoryStream Open(string assemblies, string elements) =>
        new(Encoding.UTF8.GetBytes($$"""
            {"BoltAssemblies":[{{assemblies}}],"Bolts":[{{elements}}]}
            """));
}
