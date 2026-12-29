using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using TdbIO.Internal.Export;
using Xunit;

namespace TdbIO.Tests;

public sealed class IfcExportTests
{
    [Fact]
    public void StepWriter_EscapesUnicodeAndSpecialChars()
    {
        Assert.Equal(@"\X2\04220435043A043B0430\X0\", StepWriter.Escape("Текла"));
        Assert.Equal("It''s a test", StepWriter.Escape("It's a test"));
        Assert.Equal(@"C:\\Path\\File", StepWriter.Escape(@"C:\Path\File"));
    }

    [Theory]
    // U+1F3D7 BUILDING CONSTRUCTION and U+20B9F, outside the Basic Multilingual Plane.
    [InlineData("A\U0001F3D7", @"A\X4\0001F3D7\X0\")]
    [InlineData("\U0001F3D7\U00020B9F", @"\X4\0001F3D700020B9F\X0\")]
    [InlineData("Т\U0001F3D7Т", @"\X2\0422\X0\\X4\0001F3D7\X0\\X2\0422\X0\")]
    [InlineData("\U0001F3D7\u00E9", @"\X4\0001F3D7\X0\\X\E9")]
    public void StepWriter_EscapesCharactersOutsideTheBmpAsFourByteCodes(string text, string expected)
    {
        Assert.Equal(expected, StepWriter.Escape(text));
    }

    [Fact]
    public void StepWriter_KeepsUnpairedSurrogatesAsTwoByteCodes()
    {
        Assert.Equal(@"\X2\D83C\X0\a\X2\DFD7\X0\", StepWriter.Escape("\uD83Ca\uDFD7"));
    }

    [Fact]
    public void StepWriter_FormatsRealsCorrectly()
    {
        Assert.Equal("0.", StepWriter.Real(0));
        Assert.Equal("12.5", StepWriter.Real(12.5));
        Assert.Equal("-100.", StepWriter.Real(-100));
    }

    [Fact]
    public void StepWriter_RejectsNonFiniteReals()
    {
        Assert.Throws<InvalidDataException>(() => StepWriter.Real(double.NaN));
        Assert.Throws<InvalidDataException>(() => StepWriter.Real(double.PositiveInfinity));
        Assert.Throws<InvalidDataException>(() => StepWriter.RealExact(double.NaN));
        Assert.Throws<InvalidDataException>(() => StepWriter.RealExact(double.NegativeInfinity));
    }

    [Fact]
    public void TeklaModel_ToIfc_RejectsNonFiniteProfile()
    {
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 6000, 0, 0);
        var beam = new ModelPart(
            id: 101,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: null,
            assemblyId: null,
            name: "BEAM",
            profile: "PLNaN*200",
            material: "S355J2",
            prefix: "B",
            startNumber: 1,
            positionNumber: 1,
            @class: 3,
            finish: "",
            startPoint: p0,
            endPoint: p1,
            length: 6000,
            coordinateSystem: null);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.NewGuid(), assemblies: [], parts: [beam], bolts: [], welds: [], objects: [beam]);

        Assert.Throws<InvalidDataException>(() => model.ToIfc());
    }

    [Fact]
    public void TeklaModel_ToIfc_AcceptsFiniteCustomProfileWithSubstrings()
    {
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 6000, 0, 0);
        var beam = new ModelPart(
            id: 101,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: null,
            assemblyId: null,
            name: "BEAM",
            profile: "CUSTOM_NANO200",
            material: "S355J2",
            prefix: "B",
            startNumber: 1,
            positionNumber: 1,
            @class: 3,
            finish: "",
            startPoint: p0,
            endPoint: p1,
            length: 6000,
            coordinateSystem: null);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.NewGuid(), assemblies: [], parts: [beam], bolts: [], welds: [], objects: [beam]);

        string ifc = model.ToIfc();
        Assert.Contains("CUSTOM_NANO200", ifc);
    }

    [Fact]
    public void TeklaModel_ToIfc_RecordsTheEngineVersion()
    {
        var model = CreateSyntheticModel();
        string version = typeof(TeklaModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

        string ifc = model.ToIfc();

        Assert.Matches($@"IFCAPPLICATION\(#\d+,'{Regex.Escape(version)}',", ifc);
    }

    [Fact]
    public void TeklaModel_ExportsValidIfc2x3()
    {
        var model = CreateSyntheticModel();
        string ifc = model.ToIfc();

        Assert.StartsWith("ISO-10303-21;", ifc);
        Assert.Contains("FILE_SCHEMA(('IFC2X3'));", ifc);
        Assert.Contains("IFCPROJECT", ifc);
        Assert.Contains("IFCSITE", ifc);
        Assert.Contains("IFCBUILDING", ifc);
        Assert.Contains("IFCBUILDINGSTOREY", ifc);
        Assert.Contains("IFCELEMENTASSEMBLY", ifc);
        Assert.Contains("IFCBEAM", ifc);
        Assert.Contains("IFCCOLUMN", ifc);
        Assert.Contains("IFCPLATE", ifc);
        Assert.Contains("IFCMECHANICALFASTENER", ifc);
        Assert.Contains("IFCFASTENER", ifc);
        Assert.Contains("IFCFACETEDBREP", ifc);
        Assert.Contains("IFCPROPERTYSET", ifc);
        Assert.Contains("IFCMATERIAL", ifc);
        Assert.Contains("IFCRELAGGREGATES", ifc);
        Assert.Contains("IFCRELCONTAINEDINSPATIALSTRUCTURE", ifc);
        Assert.Contains("END-ISO-10303-21;", ifc);
    }

    [Fact]
    public void TeklaModel_ExportsValidIfc4()
    {
        var model = CreateSyntheticModel();
        string ifc = model.ToIfc(new TeklaIfcExportOptions { SchemaVersion = "IFC4" });

        Assert.Contains("FILE_SCHEMA(('IFC4'));", ifc);
        Assert.Contains("IFCBEAM", ifc);
        Assert.Contains(".BEAM.", ifc);
        Assert.Contains("END-ISO-10303-21;", ifc);
    }

    [Fact]
    public void TeklaModel_WriteIfc_ToFileAndStream()
    {
        var model = CreateSyntheticModel();

        using var ms = new MemoryStream();
        model.WriteIfc(ms);
        string fromStream = Encoding.UTF8.GetString(ms.ToArray());
        Assert.StartsWith("ISO-10303-21;", fromStream);

        string tempPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid():N}.ifc");
        try
        {
            model.WriteIfc(tempPath);
            Assert.True(File.Exists(tempPath));
            string fromFile = File.ReadAllText(tempPath);
            Assert.StartsWith("ISO-10303-21;", fromFile);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    private static TeklaModel CreateSyntheticModel()
    {
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 6000, 0, 0);
        var p2 = new ModelPoint(3, 0, 0, 3000);

        var beam = new ModelPart(
            id: 101,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: 201,
            assemblyId: 201,
            name: "STEEL_BEAM",
            profile: "HEA300",
            material: "S355J2",
            prefix: "B",
            startNumber: 1,
            positionNumber: 1,
            @class: 3,
            finish: "PAINT",
            startPoint: p0,
            endPoint: p1,
            length: 6000,
            coordinateSystem: null,
            stringAttributes: new Dictionary<string, string> { ["COMMENT"] = "Main roof girder" },
            numericAttributes: new Dictionary<string, double> { ["WEIGHT"] = 530.4 });

        var column = new ModelPart(
            id: 102,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: null,
            assemblyId: null,
            name: "COLUMN",
            profile: "HEB300",
            material: "S355J2",
            prefix: "C",
            startNumber: 1,
            positionNumber: 1,
            @class: 4,
            finish: "",
            startPoint: p0,
            endPoint: p2,
            length: 3000,
            coordinateSystem: null);

        var plate = new ModelPart(
            id: 103,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: 201,
            assemblyId: 201,
            name: "END_PLATE",
            profile: "PL10*200",
            material: "S235JR",
            prefix: "p",
            startNumber: 1,
            positionNumber: 5,
            @class: 2,
            finish: "",
            startPoint: p0,
            endPoint: new ModelPoint(4, 200, 0, 0),
            length: 200,
            coordinateSystem: null);

        var assembly = new ModelAssembly(
            id: 201,
            guid: Guid.NewGuid(),
            type: 2,
            subtype: 0,
            phase: 1,
            parentId: null,
            name: "ROOF_BEAM_ASM",
            prefix: "A",
            startNumber: 1,
            positionNumber: 1,
            assemblyType: 0,
            @class: 3);

        beam.Assembly = assembly;
        plate.Assembly = assembly;
        assembly.MainPart = beam;
        assembly.Parts = [beam, plate];
        assembly.Secondaries = [plate];

        var bolt = new ModelBolt(
            id: 301,
            guid: Guid.NewGuid(),
            type: 9,
            subtype: 0,
            phase: 1,
            parentId: 201,
            assemblyId: 201,
            firstPoint: p0,
            secondPoint: p1,
            holes: [new ModelBoltHole(1, 101, beam, 0, 20, 0, 0, 0)],
            positions: [new ModelPoint(5, 100, 50, 0)]);
        bolt.Assembly = assembly;

        var weld = new ModelWeld(
            id: 401,
            guid: Guid.NewGuid(),
            type: 13,
            subtype: 0,
            phase: 1,
            parentId: 201,
            assemblyId: 201,
            commonAttrId: 501);
        weld.Assembly = assembly;

        assembly.Bolts = [bolt];
        assembly.Welds = [weld];

        var document = Db1Document.Create(Synthetic.Db1Payload([]));

        return new TeklaModel(
            document,
            Guid.NewGuid(),
            assemblies: [assembly],
            parts: [beam, column, plate],
            bolts: [bolt],
            welds: [weld],
            objects: [beam, column, plate, assembly, bolt, weld]);
    }

    [Fact]
    public void StepWriter_RealExact_PreservesSmallPrecision_AndValidStepSyntax()
    {
        double small = 1e-8;
        string formatted = StepWriter.RealExact(small);
        Assert.Equal("1.E-08", formatted);

        // Valid ISO 10303-21 STEP real syntax: must contain a decimal point in the mantissa
        int expIndex = formatted.IndexOfAny(['E', 'e']);
        Assert.True(expIndex > 0);
        Assert.Contains('.', formatted[..expIndex]);

        // Round-trip parse back to double
        double parsed = double.Parse(formatted, CultureInfo.InvariantCulture);
        Assert.Equal(small, parsed);
    }

    [Theory]
    [InlineData("IFC2X3", false)]
    [InlineData("IFC4", false)]
    [InlineData("IFC2X3", true)]
    [InlineData("IFC4", true)]
    public void Ifc_PreservesResolvedNestedAssemblyHierarchy(string schema, bool duplicate)
    {
        // Child rows precede their parents. An unresolved parent and both members of a cycle
        // are roots; a separate child of a cycle member still has a resolved parent.
        (int Id, int Parent)[] assemblies = [(300, 200), (400, 100), (200, 100), (100, 100),
            (500, 999), (800, 600), (700, 600), (600, 700)];
        (int Id, int Assembly)[] parts = [(101, 100), (201, 200), (301, 300), (901, 0)];
        var assemblyRows = assemblies.Select(a => Assembly(a.Id, a.Id == 200 ? "Canonical child" : "")).ToList();
        if (duplicate) assemblyRows.Insert(0, Assembly(200, "Earlier duplicate"));
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1], assemblies.Select(a => Object(a.Id, a.Parent, 1))
                .Concat(parts.Select(p => Object(p.Id, p.Assembly, 2))).ToArray()),
            Synthetic.Db1Section(2, 92, [1], assemblyRows.ToArray()),
            Synthetic.Db1Section(10, 64, [1], parts.Select(p => Row(64, p.Id)).ToArray()))));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.Equal(duplicate ? 9 : 8, model.Assemblies.Count);
        Assert.Equal("Canonical child", model.FindAssembly(200)!.Name);
        Assert.Equal([400, 200], model.FindAssembly(100)!.Subassemblies
            .Where(a => ReferenceEquals(model.FindAssembly(a.Id), a)).Select(a => a.Id));
        Assert.Same(model.FindAssembly(200), model.FindAssembly(300)!.ParentAssembly);
        Assert.Null(model.FindAssembly(500)!.ParentAssembly);
        Assert.Null(model.FindAssembly(600)!.ParentAssembly);
        Assert.Null(model.FindAssembly(700)!.ParentAssembly);

        var entities = ParseIfcEntities(model.ToIfc(new() { SchemaVersion = schema, ExportGeometry = false }));
        var byTag = entities.Where(e => e.Value.Type is "IFCELEMENTASSEMBLY" or "IFCMEMBER")
            .ToDictionary(e => int.Parse(e.Value.Args[7].Trim('\''), CultureInfo.InvariantCulture), e => $"#{e.Key}");
        Assert.Equal(12, byTag.Count);
        Assert.Equal("'Canonical child'", entities[Reference(byTag[200])].Args[2]);
        var products = entities.Values.Where(e => e.Type is "IFCELEMENTASSEMBLY" or "IFCMEMBER").ToArray();
        Assert.Equal(products.Length, products.Select(e => e.Args[0]).Distinct().Count());
        var aggregates = entities.Values.Where(e => e.Type == "IFCRELAGGREGATES").ToArray();
        AssertChildren(100, 101, 400, 200);
        AssertChildren(200, 201, 300);
        AssertChildren(300, 301);
        AssertChildren(600, 800);
        Assert.Equal(7, aggregates.Length); // three spatial relations, four assembly relations
        var contained = Assert.Single(entities.Values, e => e.Type == "IFCRELCONTAINEDINSPATIALSTRUCTURE");
        Assert.Equal(new[] { 100, 500, 700, 600, 901 }.Select(id => byTag[id]).Order(),
            ParseStepArgs(contained.Args[4][1..^1]).Order());

        string storeyPlacement = Assert.Single(entities.Values, e => e.Type == "IFCBUILDINGSTOREY").Args[5];
        foreach (int id in new[] { 100, 500, 700, 600, 901 })
            Assert.Equal(storeyPlacement, entities[Reference(Placement(id))].Args[0]);

        // Disabling assembly export keeps every part directly in the storey.
        var flat = ParseIfcEntities(model.ToIfc(new() { SchemaVersion = schema, ExportGeometry = false, ExportAssemblies = false }));
        Assert.DoesNotContain(flat.Values, e => e.Type == "IFCELEMENTASSEMBLY");
        Assert.Equal(3, flat.Values.Count(e => e.Type == "IFCRELAGGREGATES"));
        var flatContained = Assert.Single(flat.Values, e => e.Type == "IFCRELCONTAINEDINSPATIALSTRUCTURE");
        Assert.Equal(flat.Where(e => e.Value.Type == "IFCMEMBER").Select(e => $"#{e.Key}").Order(),
            ParseStepArgs(flatContained.Args[4][1..^1]).Order());
        string flatStoreyPlacement = Assert.Single(flat.Values, e => e.Type == "IFCBUILDINGSTOREY").Args[5];
        foreach (var part in flat.Values.Where(e => e.Type == "IFCMEMBER"))
            Assert.Equal(flatStoreyPlacement, flat[Reference(part.Args[5])].Args[0]);

        string Placement(int id) => entities[Reference(byTag[id])].Args[5];
        static int Reference(string value) => int.Parse(value.TrimStart('#'), CultureInfo.InvariantCulture);

        void AssertChildren(int parent, params int[] children)
        {
            var relation = Assert.Single(aggregates, e => e.Args[4] == byTag[parent]);
            Assert.Equal(children.Select(id => byTag[id]), ParseStepArgs(relation.Args[5][1..^1]));
            foreach (int child in children)
                Assert.Equal(Placement(parent), entities[Reference(Placement(child))].Args[0]);
        }

        static (byte, byte[], int, int) Assembly(int id, string name)
        {
            var row = Row(92, id);
            Encoding.ASCII.GetBytes(name).CopyTo(row.Item2, 20);
            return row;
        }

        static (byte, byte[], int, int) Row(int size, int id)
        {
            var body = new byte[size];
            Synthetic.Le32(id).CopyTo(body, 0);
            return (4, body, 1, 8);
        }

        static (byte, byte[], int, int) Object(int id, int assembly, int type)
        {
            var row = Row(72, id);
            Synthetic.Le32(id).CopyTo(row.Item2, 4);
            Synthetic.Le32(assembly).CopyTo(row.Item2, 8);
            Synthetic.Le32(type).CopyTo(row.Item2, 28);
            return row;
        }
    }

    [Theory]
    [InlineData("IFC2X3", true)]
    [InlineData("IFC4", true)]
    [InlineData("IFC2X3", false)]
    [InlineData("IFC4", false)]
    public void Ifc_DuplicatePartRowsUseCanonicalMeshAndMembership(string schema, bool exportAssemblies)
    {
        // Two active table-10 rows refer to different endpoints but share one object identity.
        // The native model retains both; its lookup selects the last row.
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1], Object(100, 100, 1), Object(200, 100, 1), Object(201, 200, 2), Object(901, 0, 2)),
            Synthetic.Db1Section(2, 92, [1], Row(92, 200), Row(92, 100)),
            Synthetic.Db1Section(10, 64, [1], Part(201, 1, 2), Part(901, 5, 6), Part(201, 3, 4)),
            Synthetic.Db1Section(13, 32, [1], Point(1, 0), Point(2, 1000), Point(3, 5000), Point(4, 7000),
                Point(5, 10000), Point(6, 11000)))));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.Equal(3, model.Parts.Count);
        Assert.Equal(5000, model.FindPart(201)!.StartPoint!.Value.X);
        Assert.Equal(2, model.FindAssembly(200)!.Parts.Count);
        (int PartCount, int ProxyBoxCount, int MissingBodyCount) counts = default;
        var entities = ParseIfcEntities(model.ToIfc(new()
        {
            SchemaVersion = schema, ExportAssemblies = exportAssemblies, ReportGeometry = value => counts = value,
        }));
        var parts = entities.Where(e => e.Value.Type == "IFCMEMBER").ToArray();
        Assert.Equal(2, parts.Length);
        Assert.Equal(2, parts.Select(e => e.Value.Args[0]).Distinct().Count());
        Assert.Equal(2, entities.Values.Count(e => e.Type == "IFCFACETEDBREP"));
        Assert.Equal((2, 2, 0), counts);
        var member = Assert.Single(parts, e => e.Value.Args[7] == "'201'");
        var shape = entities[Reference(member.Value.Args[6])];
        var representation = entities[Reference(shape.Args[2])];
        var body = entities[Reference(representation.Args[3])];
        Assert.Equal("IFCFACETEDBREP", body.Type);
        var shell = entities[Reference(body.Args[0])];
        var faceIds = ParseStepArgs(shell.Args[0][1..^1]).Select(Reference).ToArray();
        Assert.Equal(5d, Cap(faceIds[0]));
        Assert.Equal(7d, Cap(faceIds[1]));

        string memberRef = $"#{member.Key}";
        string storeyPlacement = Assert.Single(entities.Values, e => e.Type == "IFCBUILDINGSTOREY").Args[5];
        string parentPlacement = storeyPlacement;
        var contained = Assert.Single(entities.Values, e => e.Type == "IFCRELCONTAINEDINSPATIALSTRUCTURE");
        var spatialChildren = ParseStepArgs(contained.Args[4][1..^1]);
        Assert.Contains($"#{Assert.Single(parts, e => e.Value.Args[7] == "'901'").Key}", spatialChildren);
        if (exportAssemblies)
        {
            var child = Assert.Single(entities, e => e.Value.Type == "IFCELEMENTASSEMBLY" && e.Value.Args[7] == "'200'");
            var aggregate = Assert.Single(entities.Values, e => e.Type == "IFCRELAGGREGATES" && e.Args[4] == $"#{child.Key}");
            Assert.Equal(memberRef, Assert.Single(ParseStepArgs(aggregate.Args[5][1..^1])));
            Assert.DoesNotContain(memberRef, spatialChildren);
            parentPlacement = child.Value.Args[5];
        }
        else
        {
            Assert.DoesNotContain(entities.Values, e => e.Type == "IFCELEMENTASSEMBLY");
            Assert.Contains(memberRef, spatialChildren);
        }
        Assert.Equal(parentPlacement, entities[Reference(member.Value.Args[5])].Args[0]);

        double Cap(int faceId)
        {
            var bound = entities[Reference(entities[faceId].Args[0])];
            var loop = entities[Reference(bound.Args[0])];
            return Assert.Single(ParseStepArgs(loop.Args[0][1..^1]).Select(Reference)
                .Select(id => double.Parse(entities[id].Args[0].TrimStart('(').Split(',')[0], CultureInfo.InvariantCulture)).Distinct());
        }

        static int Reference(string value) => int.Parse(value.Trim(' ', '(', ')', '#'), CultureInfo.InvariantCulture);
        static (byte, byte[], int, int) Row(int size, int id)
        {
            var body = new byte[size];
            Synthetic.Le32(id).CopyTo(body, 0);
            return (4, body, 1, 8);
        }
        static (byte, byte[], int, int) Object(int id, int assembly, int type)
        {
            var row = Row(72, id);
            Synthetic.Le32(id).CopyTo(row.Item2, 4);
            Synthetic.Le32(assembly).CopyTo(row.Item2, 8);
            Synthetic.Le32(type).CopyTo(row.Item2, 28);
            return row;
        }
        static (byte, byte[], int, int) Part(int id, int start, int end)
        {
            var row = Row(64, id);
            Synthetic.Le32(start).CopyTo(row.Item2, 12);
            Synthetic.Le32(end).CopyTo(row.Item2, 16);
            return row;
        }
        static (byte, byte[], int, int) Point(int id, double x)
        {
            var row = Row(32, id);
            System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(row.Item2.AsSpan(8), x);
            return row;
        }
    }

    [Fact]
    public void Ifc_SchemaConformance_Ifc2x3()
    {
        var model = CreateSyntheticModel();
        string ifc = model.ToIfc(new TeklaIfcExportOptions { SchemaVersion = "IFC2X3" });
        var entities = ParseIfcEntities(ifc);

        var buildings = entities.Values.Where(e => e.Type == "IFCBUILDING").ToList();
        Assert.NotEmpty(buildings);
        Assert.All(buildings, b => Assert.Equal(12, b.Args.Count));

        var assemblies = entities.Values.Where(e => e.Type == "IFCELEMENTASSEMBLY").ToList();
        Assert.NotEmpty(assemblies);
        Assert.All(assemblies, a => Assert.Equal(10, a.Args.Count));

        var materials = entities.Values.Where(e => e.Type == "IFCMATERIAL").ToList();
        Assert.NotEmpty(materials);
        Assert.All(materials, m => Assert.Single(m.Args));

        var bolts = entities.Values.Where(e => e.Type == "IFCMECHANICALFASTENER").ToList();
        Assert.NotEmpty(bolts);
        Assert.All(bolts, b => Assert.Equal(10, b.Args.Count));

        var welds = entities.Values.Where(e => e.Type == "IFCFASTENER").ToList();
        Assert.NotEmpty(welds);
        Assert.All(welds, w => Assert.Equal(8, w.Args.Count));
    }

    [Fact]
    public void Ifc_SchemaConformance_Ifc4()
    {
        var model = CreateSyntheticModel();
        string ifc = model.ToIfc(new TeklaIfcExportOptions { SchemaVersion = "IFC4" });
        var entities = ParseIfcEntities(ifc);

        var buildings = entities.Values.Where(e => e.Type == "IFCBUILDING").ToList();
        Assert.NotEmpty(buildings);
        Assert.All(buildings, b => Assert.Equal(12, b.Args.Count));

        var assemblies = entities.Values.Where(e => e.Type == "IFCELEMENTASSEMBLY").ToList();
        Assert.NotEmpty(assemblies);
        Assert.All(assemblies, a => Assert.Equal(10, a.Args.Count));

        var materials = entities.Values.Where(e => e.Type == "IFCMATERIAL").ToList();
        Assert.NotEmpty(materials);
        Assert.All(materials, m => Assert.Equal(3, m.Args.Count));

        var bolts = entities.Values.Where(e => e.Type == "IFCMECHANICALFASTENER").ToList();
        Assert.NotEmpty(bolts);
        Assert.All(bolts, b =>
        {
            Assert.Equal(11, b.Args.Count);
            Assert.Equal(".BOLT.", b.Args[10]);
        });

        var welds = entities.Values.Where(e => e.Type == "IFCFASTENER").ToList();
        Assert.NotEmpty(welds);
        Assert.All(welds, w =>
        {
            Assert.Equal(9, w.Args.Count);
            Assert.Equal(".WELD.", w.Args[8]);
        });

        var plates = entities.Values.Where(e => e.Type == "IFCPLATE").ToList();
        Assert.NotEmpty(plates);
        Assert.All(plates, p =>
        {
            Assert.Equal(9, p.Args.Count);
            Assert.NotEqual(".PLATE.", p.Args[8]);
            Assert.Equal(".NOTDEFINED.", p.Args[8]);
        });
    }

    [Fact]
    public void Ifc_ExportGeometryFalse_OmitsProductDefinitionShape()
    {
        var model = CreateSyntheticModel();
        string ifc = model.ToIfc(new TeklaIfcExportOptions { ExportGeometry = false });
        var entities = ParseIfcEntities(ifc);

        Assert.DoesNotContain(entities.Values, e => e.Type == "IFCPRODUCTDEFINITIONSHAPE");

        var beams = entities.Values.Where(e => e.Type == "IFCBEAM").ToList();
        Assert.NotEmpty(beams);
        Assert.All(beams, b => Assert.Equal("$", b.Args[6]));

        var columns = entities.Values.Where(e => e.Type == "IFCCOLUMN").ToList();
        Assert.NotEmpty(columns);
        Assert.All(columns, c => Assert.Equal("$", c.Args[6]));
    }

    // An axis shorter than 0.001 mm gives no direction to build a box along, in either unit of the output.
    [Theory]
    [InlineData(0.0, true, 0)]
    [InlineData(0.0005, true, 0)]
    [InlineData(0.0005, false, 0)]
    [InlineData(0.002, true, 1)]
    [InlineData(0.002, false, 1)]
    public void Ifc_PartWithCoincidentEndPoints_HasNoBody(double lengthMm, bool metres, int bodies)
    {
        var p0 = new ModelPoint(1, 100, 200, 300);
        var p1 = new ModelPoint(2, 100, 200, 300 + lengthMm);
        var part = new ModelPart(1, Guid.Empty, 1, 0, 1, null, null, "PART", "PL10", "S235", "", 1, 1, 1, "", p0, p1, lengthMm, null);
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.Empty, [], [part], [], [], [part]);

        var entities = ParseIfcEntities(model.ToIfc(new TeklaIfcExportOptions { ConvertMmToMetres = metres }));

        Assert.Equal(bodies, entities.Values.Count(e => e.Type == "IFCFACETEDBREP"));
        Assert.Equal(bodies, entities.Values.Count(e => e.Type == "IFCPRODUCTDEFINITIONSHAPE"));
        var element = Assert.Single(entities.Values, e => e.Type is "IFCBEAM" or "IFCCOLUMN" or "IFCPLATE" or "IFCMEMBER");
        Assert.Equal(bodies == 0, element.Args[6] == "$");
    }

    [Fact]
    public void Ifc_Units_ConvertMmToMetres_ScalesLengthAndDeclaresUnit()
    {
        var model = CreateSyntheticModel();

        // 1. ConvertMmToMetres = true (default)
        string ifcM = model.ToIfc(new TeklaIfcExportOptions { ConvertMmToMetres = true });
        Assert.Contains("IFCSIUNIT(*,.LENGTHUNIT.,$,.METRE.);", ifcM);
        Assert.Contains("IFCLENGTHMEASURE(6.)", ifcM);
        Assert.DoesNotContain("IFCLENGTHMEASURE(6000.)", ifcM);

        // 2. ConvertMmToMetres = false
        string ifcMm = model.ToIfc(new TeklaIfcExportOptions { ConvertMmToMetres = false });
        Assert.Contains("IFCSIUNIT(*,.LENGTHUNIT.,.MILLI.,.METRE.);", ifcMm);
        Assert.Contains("IFCLENGTHMEASURE(6000.)", ifcMm);
    }

    [Fact]
    public void Ifc_GuidEmpty_Matches_IOScene_IfcGuid()
    {
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 1000, 0, 0);
        var part = new ModelPart(1, Guid.Empty, 1, 0, 1, null, null, "PART", "PL10", "S235", "", 1, 1, 1, "", p0, p1, 1000, null);
        var asm = new ModelAssembly(2, Guid.Empty, 2, 0, 1, null, "ASM", "A", 1, 1, 0, 1);
        var bolt = new ModelBolt(3, Guid.Empty, 9, 0, 1, null, null, p0, p1, [], []);
        var weld = new ModelWeld(4, Guid.Empty, 13, 0, 1, null, null, 1);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.Empty, [asm], [part], [bolt], [weld], [part, asm, bolt, weld]);

        string ifc = model.ToIfc();
        var entities = ParseIfcEntities(ifc);

        var ifcPart = Assert.Single(entities.Values, e => e.Type == "IFCPLATE" || e.Type == "IFCMEMBER");
        Assert.Equal($"'{part.IfcGuid}'", ifcPart.Args[0]);

        var ifcAsm = Assert.Single(entities.Values, e => e.Type == "IFCELEMENTASSEMBLY");
        Assert.Equal($"'{asm.IfcGuid}'", ifcAsm.Args[0]);

        var ifcBolt = Assert.Single(entities.Values, e => e.Type == "IFCMECHANICALFASTENER");
        Assert.Equal($"'{bolt.IfcGuid}'", ifcBolt.Args[0]);

        var ifcWeld = Assert.Single(entities.Values, e => e.Type == "IFCFASTENER");
        Assert.Equal($"'{weld.IfcGuid}'", ifcWeld.Args[0]);
    }

    [Theory]
    [InlineData("IFC2X3")]
    [InlineData("IFC4")]
    public void Ifc_CustomPropertiesKeepEveryValueWithoutDuplicateNames(string schema)
    {
        var ifc = CreateCollidingPropertyModel().ToIfc(new TeklaIfcExportOptions { SchemaVersion = schema });
        var entities = ParseIfcEntities(ifc);

        var part = Properties("Tekla_PartAttributes");
        Assert.Equal("IFCLENGTHMEASURE(1.)", part["'Tekla_Length'"]);
        Assert.Equal("IFCLABEL('custom length')", part["'Tekla_Length [text 2]'"]);
        Assert.Equal("IFCLABEL('already named')", part["'Tekla_Length [text]'"]);
        Assert.Equal("IFCREAL(42.)", part["'Tekla_Length [number]'"]);
        Assert.Equal("IFCLABEL('word')", part["'Tekla_Code'"]);
        Assert.Equal("IFCREAL(7.)", part["'Tekla_Code [number]'"]);
        Assert.Equal("IFCLABEL('native name')", part["'Tekla_FreeName'"]);
        Assert.DoesNotContain("'Tekla_EmptyNote'", part.Keys);

        var assembly = Properties("Tekla_AssemblyAttributes");
        Assert.Equal("IFCINTEGER(1)", assembly["'Tekla_Phase'"]);
        Assert.Equal("IFCLABEL('custom phase')", assembly["'Tekla_Phase [text]'"]);
        Assert.Equal("IFCREAL(17.)", assembly["'Tekla_Phase [number]'"]);
        Assert.DoesNotContain("'Tekla_EmptyNote'", assembly.Keys);

        var bolt = Properties("Tekla_BoltAttributes");
        Assert.Equal("IFCLABEL('custom phase')", bolt["'Tekla_Phase [text]'"]);
        Assert.Equal("IFCLABEL('')", bolt["'Tekla_EmptyNote'"]);

        var weld = Properties("Tekla_WeldAttributes");
        Assert.Equal("IFCLABEL('custom phase')", weld["'Tekla_Phase [text]'"]);
        Assert.Equal("IFCLABEL('')", weld["'Tekla_EmptyNote'"]);

        Dictionary<string, string> Properties(string set)
        {
            var props = Assert.Single(entities.Values,
                e => e.Type == "IFCPROPERTYSET" && e.Args[2] == $"'{set}'").Args[4];
            // ToDictionary also verifies every property name is unique in this set.
            return props.Trim('(', ')').Split(',')
                .Select(reference => entities[int.Parse(reference.TrimStart('#'), CultureInfo.InvariantCulture)].Args)
                .ToDictionary(args => args[0], args => args[2], StringComparer.Ordinal);
        }
    }

    private static TeklaModel CreateCollidingPropertyModel()
    {
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 1000, 0, 0);
        var phase = new Dictionary<string, string> { ["Phase"] = "custom phase", ["EmptyNote"] = "" };
        var part = new ModelPart(1, Guid.Empty, 1, 0, 1, null, null, "PART", "PL10", "S235", "", 1, 1, 1, "", p0, p1, 1000, null,
            new Dictionary<string, string>
            {
                ["Length"] = "custom length", ["Length [text]"] = "already named",
                ["Code"] = "word", ["FreeName"] = "native name", ["EmptyNote"] = "",
            },
            new Dictionary<string, double> { ["Length"] = 42, ["Code"] = 7 });
        var asm = new ModelAssembly(2, Guid.Empty, 2, 0, 1, null, "ASM", "A", 1, 1, 0, 1,
            phase, new Dictionary<string, double> { ["Phase"] = 17 });
        var bolt = new ModelBolt(3, Guid.Empty, 9, 0, 1, null, null, p0, p1, [], [], phase);
        var weld = new ModelWeld(4, Guid.Empty, 13, 0, 1, null, null, 1, phase);
        return new TeklaModel(Db1Document.Create(Synthetic.Db1Payload([])), Guid.Empty,
            [asm], [part], [bolt], [weld], [part, asm, bolt, weld]);
    }

    private static List<string> ParseStepArgs(string argsText)
    {
        var list = new List<string>();
        int depth = 0;
        bool inQuote = false;
        int start = 0;
        for (int i = 0; i < argsText.Length; i++)
        {
            char c = argsText[i];
            if (c == '\'')
            {
                if (inQuote && i + 1 < argsText.Length && argsText[i + 1] == '\'')
                {
                    i++; // skip escaped quote ''
                }
                else
                {
                    inQuote = !inQuote;
                }
            }
            else if (!inQuote)
            {
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == ',' && depth == 0)
                {
                    list.Add(argsText[start..i].Trim());
                    start = i + 1;
                }
            }
        }
        list.Add(argsText[start..].Trim());
        return list;
    }

    private static Dictionary<int, (string Type, List<string> Args)> ParseIfcEntities(string ifc)
    {
        var dict = new Dictionary<int, (string Type, List<string> Args)>();
        foreach (var line in ifc.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!line.StartsWith('#')) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            int id = int.Parse(line[1..eq].Trim(), CultureInfo.InvariantCulture);
            int openParen = line.IndexOf('(', eq);
            int closeParen = line.LastIndexOf(')');
            if (openParen < 0 || closeParen <= openParen) continue;
            string type = line[(eq + 1)..openParen].Trim();
            string argsText = line[(openParen + 1)..closeParen];
            var args = ParseStepArgs(argsText);
            dict[id] = (type, args);
        }
        return dict;
    }

    [Theory]
    [InlineData("IFC2X3", true, "D", "80", false)]
    [InlineData("IFC4", false, "D", "80", true)]
    [InlineData("IFC2X3", false, "PD", "80*10", true)]
    [InlineData("IFC4", true, "PD", "80*10", false)]
    public void WritesResolvedRoundStockAsSweptSolid(string schema, bool metres, string prefix, string parameters, bool reverse)
    {
        var start = new ModelVector3D(100, 200, 300);
        var end = new ModelVector3D(400, 600, 1500);
        var height = new ModelVector3D(0.8, -0.6, 0);
        if (reverse) (start, end) = (end, start);
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1(prefix, parameters,
            reference: (start, end, height)));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.NotNull(Assert.Single(model.Parts).ResolveRoundMemberGeometry());
        var entities = ParseIfcEntities(model.ToIfc(new() { SchemaVersion = schema, ConvertMmToMetres = metres }));
        Assert.DoesNotContain(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
        var solid = Assert.Single(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
        var shape = Assert.Single(entities.Values, entity => entity.Type == "IFCSHAPEREPRESENTATION");
        Assert.Equal("'SweptSolid'", shape.Args[2]);

        var profile = entities[Reference(solid.Args[0])];
        Assert.Equal(prefix == "D" ? "IFCCIRCLEPROFILEDEF" : "IFCCIRCLEHOLLOWPROFILEDEF", profile.Type);
        Assert.Equal(".AREA.", profile.Args[0]);
        Assert.Equal("IFCAXIS2PLACEMENT2D", entities[Reference(profile.Args[2])].Type);
        double scale = metres ? .001 : 1;
        Assert.Equal(40 * scale, Real(profile.Args[3]), 12);
        if (prefix == "PD")
            Assert.Equal(10 * scale, Real(profile.Args[4]), 12);

        var placement = entities[Reference(solid.Args[1])];
        Assert.Equal("IFCAXIS2PLACEMENT3D", placement.Type);
        var origin = Vector(entities[Reference(placement.Args[0])].Args[0]);
        var axis = Vector(entities[Reference(placement.Args[1])].Args[0]);
        var refDirection = Vector(entities[Reference(placement.Args[2])].Args[0]);
        var expectedAxis = new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z).Unit()!.Value;
        Assert.Equal(start.X * scale, origin.X, 12);
        Assert.Equal(start.Y * scale, origin.Y, 12);
        Assert.Equal(start.Z * scale, origin.Z, 12);
        Assert.Equal(expectedAxis.X, axis.X, 12);
        Assert.Equal(expectedAxis.Y, axis.Y, 12);
        Assert.Equal(expectedAxis.Z, axis.Z, 12);
        Assert.Equal(0, axis.Dot(refDirection), 12);
        Assert.Equal(new ModelVector3D(0, 0, 1), Vector(entities[Reference(solid.Args[2])].Args[0]));
        Assert.Equal(1300 * scale, Real(solid.Args[3]), 10);

        static int Reference(string value) => int.Parse(value.Trim().TrimStart('#'), CultureInfo.InvariantCulture);
        static double Real(string value) => double.Parse(value, CultureInfo.InvariantCulture);
        static ModelVector3D Vector(string list)
        {
            var values = list.Trim('(', ')').Split(',').Select(Real).ToArray();
            return new(values[0], values[1], values[2]);
        }
    }

    [Theory]
    [InlineData(27)]
    [InlineData(-27)]
    public void RoundStockSweptPlacementRetainsDecodedDepthOffset(double offset)
    {
        var part = new ModelPart(15, Guid.Empty, 2, 0, 1, null, null, "Bar", "D80", "Steel",
            "", 1, 1, 1, "", new(1, 100, -40, 60), new(2, 100, 960, 60), 1000, null)
        {
            LocalFrame = new(new(100 + offset, -40, 60), new(3, new(0, 1, 0), new(0, 0, 1))),
            RoundSection = new(80, 0),
            RoundSectionDepthOffset = offset,
        };
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.Empty, assemblies: [], parts: [part], bolts: [], welds: [], objects: [part]);
        Assert.Equal(new ModelVector3D(100 + offset, -40, 60), part.ResolveRoundMemberGeometry()!.Value.StartCenter);
        var entities = ParseIfcEntities(model.ToIfc());
        var solid = Assert.Single(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
        var placement = entities[Reference(solid.Args[1])];
        var coordinates = entities[Reference(placement.Args[0])].Args[0].Trim('(', ')').Split(',')
            .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal((100 + offset) * .001, coordinates[0], 12);
        Assert.Equal(-.04, coordinates[1], 12);
        Assert.Equal(.06, coordinates[2], 12);

        static int Reference(string value) => int.Parse(value.Trim().TrimStart('#'), CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("IFC2X3", true, 1e16, 1e16 + 12)]
    [InlineData("IFC4", false, 1e16, 1e16 + 12)]
    // One millimetre at 2^42 metres: multiplying by 0.001 rounds one end a spacing away from the written sweep.
    [InlineData("IFC2X3", true, 4398046511104016d, 4398046511104017d)]
    [InlineData("IFC4", true, 4398046511104017d, 4398046511104016d)]
    public void RoundStockKeepsIntrinsicLengthBeforeUnitScaling(string schema, bool metres, double startX, double endX)
    {
        var start = new ModelVector3D(startX, 0, 0);
        var end = new ModelVector3D(endX, 0, 0);
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("D", "80",
            reference: (start, end, new(0, 0, 1))));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.NotNull(Assert.Single(model.Parts).ResolveRoundMemberGeometry());
        var entities = ParseIfcEntities(model.ToIfc(new() { SchemaVersion = schema, ConvertMmToMetres = metres }));
        var solid = Assert.Single(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
        Assert.Equal(Math.Abs(endX - startX) * (metres ? .001 : 1),
            double.Parse(solid.Args[3], CultureInfo.InvariantCulture), 12);
    }

    [Theory]
    [InlineData(0, 0, 1, 2, true)]
    [InlineData(1000.0 * (1L << 43), 1000.0 * (1L << 44), 1, 2, false)]
    [InlineData(1000.0 * (1L << 44), 1000.0 * (1L << 43), 2, 1, false)]
    [InlineData(1000.0 * (1L << 43), 1000.0 * (1L << 44), 8, 16, true)]
    public void RoundStockRequiresSeparateCapRims(double x, double y, double dx, double dy, bool swept)
    {
        // Far from the origin the two cap centres can differ while matching rim points round together.
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("D", "24",
            reference: (new(x, y, 0), new(x + dx, y + dy, 0), new(0, 0, 1))));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.NotNull(Assert.Single(model.Parts).ResolveRoundMemberGeometry());
        foreach (bool metres in new[] { true, false })
        {
            var entities = ParseIfcEntities(model.ToIfc(new() { ConvertMmToMetres = metres }));
            if (swept)
                Assert.Single(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
            else
            {
                Assert.DoesNotContain(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
                // The proxy caps also collapse, so no closed shell is emitted.
                Assert.DoesNotContain(entities.Values, entity =>
                    entity.Type is "IFCFACETEDBREP" or "IFCCLOSEDSHELL");
            }
        }
    }

    [Theory]
    [InlineData(0d, 100d, 200d, true, true, false, "IFC2X3")]
    [InlineData(10000000000000018d, 10000000000000118d, 10000000000000218d, true, false, false, "IFC2X3")]
    [InlineData(10000000000000026d, 10000000000000126d, 10000000000000226d, false, true, false, "IFC2X3")]
    [InlineData(10000000000000018d, 10000000000000118d, 10000000000000218d, true, false, true, "IFC2X3")]
    [InlineData(10000000000000026d, 10000000000000126d, 10000000000000226d, false, true, true, "IFC2X3")]
    [InlineData(10000000000000018d, 10000000000000118d, 10000000000000218d, true, false, true, "IFC4")]
    [InlineData(10000000000000026d, 10000000000000126d, 10000000000000226d, false, true, true, "IFC4")]
    public void RoundStockBodiesMeetAtSharedStation(double x0, double x1, double x2, bool firstSwept, bool secondSwept, bool nested, string schema)
    {
        ModelPart Bar(int id, double startX, double endX) => new ModelPart(id, Guid.NewGuid(), 2, 0, 1, null, null,
            "Bar", "D80", "Steel", "", 1, 1, 1, "", new(1, startX, 0, 0), new(2, endX, 0, 0), endX - startX, null)
        {
            LocalFrame = new(new(startX, 0, 0), new(3, new(1, 0, 0), new(0, 0, 1))),
            RoundSection = new(80, 0),
            ISectionPlacement = new(0, 0),
        };
        var first = Bar(1, x0, x1);
        var second = Bar(2, x1, x2);
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        ModelAssembly[] assemblies = [];
        if (nested)
        {
            var root = new ModelAssembly(100, Guid.Empty, 1, 0, 1, null, "Root", "", 0, 0, 0, 0);
            var child = new ModelAssembly(200, Guid.Empty, 1, 0, 1, null, "Child", "", 0, 0, 0, 0) { ParentAssembly = root };
            root.Subassemblies = [child];
            child.Parts = [first, second];
            first.Assembly = second.Assembly = child;
            assemblies = [child, root];
        }
        var model = new TeklaModel(doc, Guid.Empty, assemblies: assemblies, parts: [first, second], bolts: [], welds: [],
            objects: [first, second, .. assemblies]);
        foreach (bool metres in new[] { true, false })
        {
            var entities = ParseIfcEntities(model.ToIfc(new() { ConvertMmToMetres = metres, SchemaVersion = schema }));
            string storeyPlacement = Assert.Single(entities.Values, e => e.Type == "IFCBUILDINGSTOREY").Args[5];
            string parentPlacement = storeyPlacement;
            if (nested)
            {
                var child = Assert.Single(entities.Values, e => e.Type == "IFCELEMENTASSEMBLY" && e.Args[7] == "'200'");
                var root = Assert.Single(entities.Values, e => e.Type == "IFCELEMENTASSEMBLY" && e.Args[7] == "'100'");
                parentPlacement = child.Args[5];
                Assert.Equal(root.Args[5], entities[Reference(parentPlacement)].Args[0]);
                Assert.Equal(storeyPlacement, entities[Reference(root.Args[5])].Args[0]);
            }
            var firstCaps = Caps("'1'", firstSwept || !metres);
            var secondCaps = Caps("'2'", secondSwept || !metres);
            Assert.Equal(metres ? x0 / 1000 : x0, firstCaps.Near);
            Assert.Equal(metres ? x1 / 1000 : x1, firstCaps.Far);
            Assert.Equal(secondCaps.Near, firstCaps.Far);
            Assert.Equal(metres ? x2 / 1000 : x2, secondCaps.Far);

            (double Near, double Far) Caps(string tag, bool swept)
            {
                var member = Assert.Single(entities.Values, entity => entity.Type == "IFCMEMBER" && entity.Args[7] == tag);
                var shape = entities[Reference(member.Args[6])];
                var representation = entities[Reference(shape.Args[2])];
                var body = entities[Reference(representation.Args[3])];
                var localPlacement = entities[Reference(member.Args[5])];
                Assert.Equal(parentPlacement, localPlacement.Args[0]);
                double anchor = PlacementX(member.Args[5]);
                if (swept)
                {
                    Assert.Equal("IFCEXTRUDEDAREASOLID", body.Type);
                    var placement = entities[Reference(body.Args[1])];
                    double origin = anchor + X(entities[Reference(placement.Args[0])].Args[0]);
                    double axis = X(entities[Reference(placement.Args[1])].Args[0]);
                    double depth = double.Parse(body.Args[3], CultureInfo.InvariantCulture);
                    Assert.Equal(metres ? 0.1 : 100, depth);
                    return (origin, origin + axis * depth);
                }

                Assert.Equal("IFCFACETEDBREP", body.Type);

                var shell = entities[Reference(body.Args[0])];
                int[] faces = shell.Args[0].Trim('(', ')').Split(',').Select(Reference).ToArray();
                return (Cap(faces[0]), Cap(faces[1]));

                double Cap(int faceId)
                {
                    var bound = entities[Reference(entities[faceId].Args[0])];
                    var loop = entities[Reference(bound.Args[0])];
                    return anchor + Assert.Single(loop.Args[0].Trim('(', ')').Split(',').Select(Reference)
                        .Select(pointId => X(entities[pointId].Args[0])).Distinct());
                }
            }

            double PlacementX(string reference)
            {
                if (reference == "$") return 0;
                var local = entities[Reference(reference)];
                var axis = entities[Reference(local.Args[1])];
                return PlacementX(local.Args[0]) + X(entities[Reference(axis.Args[0])].Args[0]);
            }
        }

        static int Reference(string value) => int.Parse(value.Trim(' ', '(', ')', '#'), CultureInfo.InvariantCulture);
        static double X(string list) => double.Parse(list.TrimStart('(').Split(',')[0], CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData(0d, 0d, 0.00390625, true)]
    [InlineData(4398046511104016d, 34359738368100d, 0d, true)]
    [InlineData(4398046511104016d, 34359738368100d, 0.00390625, false)]
    public void RoundStockRimsStaySeparateWhenPlacedFromLocalCoordinates(double x, double y, double dy, bool swept)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("D", "24",
            reference: (new(x, y, 0), new(x + 0.5, y + dy, 0), new(0, 0, 1))));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.NotNull(Assert.Single(model.Parts).ResolveRoundMemberGeometry());
        var entities = ParseIfcEntities(model.ToIfc(new() { ConvertMmToMetres = true }));
        Assert.Equal(swept, entities.Values.Any(entity => entity.Type == "IFCEXTRUDEDAREASOLID"));
    }

    [Theory]
    [InlineData(0d, true)]
    [InlineData(1e20, false)]
    public void RoundStockProxyRequiresAreaOnBothWrittenCaps(double x, bool body)
    {
        // Force a proxy at both placements, keeping the same cross-section and axis direction.
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("D", "24", depth: 1,
            reference: (new(x, 0, 0), new(x, 0, 100), new(1, 0, 0))));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var entities = ParseIfcEntities(model.ToIfc(new() { ConvertMmToMetres = true }));
        var member = Assert.Single(entities.Values, entity => entity.Type == "IFCMEMBER");
        Assert.Equal(body, member.Args[6] != "$");
        Assert.Equal(body, entities.Values.Any(entity => entity.Type == "IFCCLOSEDSHELL"));
        Assert.DoesNotContain(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
    }

    [Theory]
    [InlineData(0d, 1e-7)]
    [InlineData(4398046511104016d, 0d)]
    [InlineData(4398046511104016d, 1e-7)]
    public void RoundStockSweepsSmallRadialExtentAtDistantPlacement(double startX, double endY)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("D", "80",
            reference: (new(startX, 0, 0), new(startX + 1, endY, 0), new(0, 0, 1))));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.NotNull(Assert.Single(model.Parts).ResolveRoundMemberGeometry());
        var entities = ParseIfcEntities(model.ToIfc(new() { ConvertMmToMetres = true }));
        Assert.Single(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
        Assert.DoesNotContain(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
    }

    [Theory]
    [InlineData("IFC2X3", true)]
    [InlineData("IFC4", false)]
    public void RoundStockRequiresRepresentableWallInEveryRadialDirection(string schema, bool metres)
    {
        foreach (double translation in new[] { 0d, 1e16 })
        {
            var start = new ModelVector3D(translation, translation, 0);
            var end = new ModelVector3D(translation, translation, 100);
            using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("PD", "2.4*0.4",
                reference: (start, end, new(1, 0, 0))));
            var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
            Assert.NotNull(Assert.Single(model.Parts).ResolveRoundMemberGeometry());
            var entities = ParseIfcEntities(model.ToIfc(new() { SchemaVersion = schema, ConvertMmToMetres = metres }));
            if (translation == 0)
                Assert.Single(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
            else
            {
                Assert.Single(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
                Assert.DoesNotContain(entities.Values, entity => entity.Type == "IFCEXTRUDEDAREASOLID");
            }
        }
    }

    [Theory]
    [InlineData("D", "0.0004")]
    [InlineData("PD", "80*0.0004")]
    public void RoundStockPrecisionIsEvaluatedInTheWrittenUnit(string prefix, string parameters)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1(prefix, parameters));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        // The same numeric representation precision is expressed in the requested IFC length unit.
        Assert.Contains("IFCFACETEDBREP", model.ToIfc(new() { ConvertMmToMetres = true }));
        Assert.Contains("IFCEXTRUDEDAREASOLID", model.ToIfc(new() { ConvertMmToMetres = false }));
    }

    [Theory]
    [InlineData("D", "80", 1)]
    [InlineData("PD", "80*40", 0)]
    [InlineData("D", "0.0004", 0)]
    [InlineData("PD", "80*0.0004", 0)]
    public void UnconfirmedOrSubprecisionRoundStockRetainsProxy(string prefix, string parameters, int depth)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1(prefix, parameters, depth: depth));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var entities = ParseIfcEntities(model.ToIfc());
        Assert.Single(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
        Assert.DoesNotContain(entities.Values, entity => entity.Type is "IFCCIRCLEPROFILEDEF" or "IFCCIRCLEHOLLOWPROFILEDEF");
    }

    [Theory]
    [InlineData("IFC2X3", true, 1, 6)]
    [InlineData("IFC4", true, 2, -6)]
    [InlineData("IFC2X3", false, 2, -6)]
    [InlineData("IFC4", false, 1, 6)]
    public void WritesResolvedRectangularStockAtItsStoredDepth(string schema, bool metres, int depth, double centerZ)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("PL", "90*12", depth: depth, frameZ: centerZ));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.NotNull(Assert.Single(model.Parts).ResolveRectangularMemberGeometry());
        var entities = ParseIfcEntities(model.ToIfc(new() { SchemaVersion = schema, ConvertMmToMetres = metres }));
        var brep = Assert.Single(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
        var shell = entities[Reference(brep.Args[0])];
        var points = shell.Args[0].Trim('(', ')').Split(',').Select(Reference)
            .Select(id => entities[Reference(entities[id].Args[0].Trim('(', ')'))])
            .SelectMany(bound => entities[Reference(bound.Args[0])].Args[0].Trim('(', ')').Split(',').Select(Reference))
            .Distinct().Select(id => entities[id].Args[0].Trim('(', ')').Split(',')
                .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray()).ToArray();
        double scale = metres ? .001 : 1;
        Assert.Equal(8, points.Length);
        foreach (double x in new[] { 0d, 1000 })
            foreach (double y in new[] { -45d, 45 })
                foreach (double z in new[] { centerZ - 6, centerZ + 6 })
                    Assert.Contains(points, point => Math.Abs(point[0] - x * scale) < 1e-9 &&
                        Math.Abs(point[1] - y * scale) < 1e-9 && Math.Abs(point[2] - z * scale) < 1e-9);

        static int Reference(string value) => int.Parse(value.Trim().TrimStart('#'), CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("90*0.0004", 0.045)]
    [InlineData("90*0.1", 0.00005)]
    public void WritesNumericRectangularStockOnlyWhenItsPlacedSectionSurvivesRepresentation(
        string parameters, double halfThickness)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("", parameters));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var entities = ParseIfcEntities(model.ToIfc());
        var brep = Assert.Single(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
        var shell = entities[Reference(brep.Args[0])];
        var points = shell.Args[0].Trim('(', ')').Split(',').Select(Reference)
            .Select(id => entities[Reference(entities[id].Args[0].Trim('(', ')'))])
            .SelectMany(bound => entities[Reference(bound.Args[0])].Args[0].Trim('(', ')').Split(',').Select(Reference))
            .Distinct().Select(id => entities[id].Args[0].Trim('(', ')').Split(',')
                .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray()).ToArray();
        Assert.Equal(8, points.Length);
        foreach (double x in new[] { 0d, 1 })
            foreach (double y in new[] { -0.045, 0.045 })
                foreach (double z in new[] { -halfThickness, halfThickness })
                    Assert.Contains(points, point => Math.Abs(point[0] - x) < 1e-9 &&
                        Math.Abs(point[1] - y) < 1e-9 && Math.Abs(point[2] - z) < 1e-9);

        static int Reference(string value) => int.Parse(value.Trim().TrimStart('#'), CultureInfo.InvariantCulture);
    }

    [Fact]
    public void KeepsElementWithoutBodyWhenPlacedStockOverflowsAndProxyCollapses()
    {
        string height = "1" + new string('0', 308);
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1(
            "", $"{height}*90", referenceY: 1.5e308));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var entities = ParseIfcEntities(model.ToIfc());
        Assert.DoesNotContain(entities.Values, entity => entity.Type is "IFCFACETEDBREP" or "IFCCLOSEDSHELL");
        var member = Assert.Single(entities.Values, entity => entity.Type == "IFCMEMBER");
        Assert.Equal("$", member.Args[6]);
    }

    [Theory]
    [InlineData(999.99853515625, false)]
    [InlineData(999.875, true)]
    public void WritesRectangularStockOutlineOnlyWhenItsPlacedSpanSurvivesRepresentation(
        double startOffset, bool outline)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1(
            "PL", "90*12", depth: 1, frameZ: 6, startOffset: (float)startOffset));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var entities = ParseIfcEntities(model.ToIfc());
        var brep = Assert.Single(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
        var shell = entities[Reference(brep.Args[0])];
        var points = shell.Args[0].Trim('(', ')').Split(',').Select(Reference)
            .Select(id => entities[Reference(entities[id].Args[0].Trim('(', ')'))])
            .SelectMany(bound => entities[Reference(bound.Args[0])].Args[0].Trim('(', ')').Split(',').Select(Reference))
            .Distinct().Select(id => entities[id].Args[0].Trim('(', ')').Split(',')
                .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray()).ToArray();
        Assert.Equal(8, points.Length);
        double[] xs = points.Select(point => point[0]).Distinct().Order().ToArray();
        Assert.Equal(2, xs.Length);
        Assert.Equal(outline ? 0.999875 : 0, xs[0], 9);
        Assert.Equal(1, xs[1], 9);

        static int Reference(string value) => int.Parse(value.Trim().TrimStart('#'), CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void WrittenRectangularStockHasTwoUsableCaps(bool distant, bool reverse)
    {
        using var stream = new MemoryStream(Synthetic.RolledRectangularStockDb1(distant, reverse));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.NotNull(Assert.Single(model.Parts).ResolveRectangularMemberGeometry());
        var entities = ParseIfcEntities(model.ToIfc());
        var brep = Assert.Single(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
        var shell = entities[Reference(brep.Args[0])];
        var faces = shell.Args[0].Trim('(', ')').Split(',').Select(Reference)
            .Select(id => entities[Reference(entities[id].Args[0].Trim('(', ')'))])
            .Select(bound => entities[Reference(bound.Args[0])].Args[0].Trim('(', ')').Split(',')
                .Select(Reference).Select(id => Point(entities[id].Args[0])).ToArray()).ToArray();
        Assert.Equal(6, faces.Length);
        foreach (var cap in faces.Take(2))
        {
            Assert.Equal(4, cap.Length);
            // Subtract the written corner before taking cross products at this translation.
            var a = Difference(cap[1], cap[0]);
            var b = Difference(cap[2], cap[0]);
            var c = Difference(cap[3], cap[0]);
            Assert.NotNull(a.Cross(b).Unit());
            Assert.NotNull(b.Cross(c).Unit());
            Assert.Equal(distant ? 2 : 4, cap.Select(point => point.Z).Distinct().Count());
        }

        static int Reference(string value) => int.Parse(value.Trim().TrimStart('#'), CultureInfo.InvariantCulture);

        static ModelVector3D Point(string list)
        {
            var values = list.Trim('(', ')').Split(',').Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
            return new(values[0], values[1], values[2]);
        }

        static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    [Theory]
    [InlineData("HI", "400-15-20*300", 14, 17400)]
    [InlineData("C", "200*60*3", 10, 942)]
    [InlineData("Z", "200*60*3", 10, 771)]
    [InlineData("HK", "400-15-20*300-100", 6, 400 * 400)]
    // The top flange overhangs the web by 0.005 mm per side, less than the representation precision.
    [InlineData("HI", "400-299.99-20*300-20*350", 14, 120996.4)]
    public void WritesParametricOutlinesAsOutwardFacetedBreps(string prefix, string parameters, int faces, double area)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1(prefix, parameters));
        string ifc = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel().ToIfc();
        var entities = ParseIfcEntities(ifc);

        var brep = Assert.Single(entities.Values, entity => entity.Type == "IFCFACETEDBREP");
        var shell = entities[Reference(brep.Args[0])];
        var faceIds = shell.Args[0].Trim('(', ')').Split(',').Select(Reference).ToArray();
        Assert.Equal(faces, faceIds.Length);

        // The divergence theorem gives the enclosed volume only for a closed shell with outward face loops.
        double volume = 0;
        foreach (int faceId in faceIds)
        {
            var bound = entities[Reference(entities[faceId].Args[0].Trim('(', ')'))];
            Assert.Equal(".T.", bound.Args[1]);
            var loop = entities[Reference(bound.Args[0])].Args[0].Trim('(', ')').Split(',')
                .Select(id => Point(entities[Reference(id)].Args[0])).ToArray();
            for (int i = 1; i + 1 < loop.Length; i++)
                volume += Dot(loop[0], Cross(loop[i], loop[i + 1])) / 6;
        }
        Assert.Equal(area * 1000 * 1e-9, volume, 12);

        static int Reference(string value) => int.Parse(value.Trim().TrimStart('#'), CultureInfo.InvariantCulture);

        static (double X, double Y, double Z) Point(string list)
        {
            var values = list.Trim('(', ')').Split(',').Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
            return (values[0], values[1], values[2]);
        }

        static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
            (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
            a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }
}
