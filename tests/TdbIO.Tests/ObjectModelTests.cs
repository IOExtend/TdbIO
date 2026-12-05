using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using TdbIO.Internal;
using Xunit;

namespace TdbIO.Tests;

public class ObjectModelTests
{
    private delegate void FillSpan(Span<byte> span);

    private static TableRow MakeRow(int size, FillSpan fill)
    {
        var bytes = new byte[size];
        fill(bytes);
        return new TableRow(100, 4, bytes, 1, 2);
    }

    private static TableRow MakeRowWithMarker(int size, byte marker, FillSpan fill)
    {
        var bytes = new byte[size];
        fill(bytes);
        return new TableRow(100, marker, bytes, 1, 2);
    }

    private static TableSection MakeSection(int rowSize, int? key, params TableRow[] rows) =>
        new(0, 0, 100, key, rowSize, [0, 0, 0], 20, rows);

    [Fact]
    public void ReadModelThrowsOnNull()
    {
        Assert.Throws<ArgumentNullException>(() => ModelBuilder.Build(null!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadModelDecodesSyntheticModelCorrectly(bool includeSecondWeldPart)
    {
        var partGuid = Guid.NewGuid();
        var assGuid = Guid.NewGuid();
        var boltGuid = Guid.NewGuid();
        var weldGuid = Guid.NewGuid();
        var secPartGuid = Guid.NewGuid();

        // 1. Table 1 (object)
        var objRow1 = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100); // Id = 100 (Assembly)
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 0);   // ParentId
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100); // AssemblyId
            assGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 2);  // Type = 2 (Assembly)
        });
        var objRow2 = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 101); // Id = 101 (Main Part)
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 0);   // ParentId
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100); // AssemblyId = 100
            partGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 1);  // Type = 1 (Part)
        });
        var objRow3 = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 102); // Id = 102 (Secondary Part)
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 0);   // ParentId
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100); // AssemblyId = 100
            secPartGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 1);  // Type = 1 (Part)
        });
        var objRow4 = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 103); // Id = 103 (Bolt)
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 100); // ParentId
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100); // AssemblyId = 100
            boltGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 9);  // Type = 9 (Bolt)
        });
        var objRow5 = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 104); // Id = 104 (Weld)
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 100); // ParentId
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100); // AssemblyId = 100
            weldGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 13); // Type = 13 (Weld)
        });
        var objSec = MakeSection(ObjectRow.ExpectedRowSize, ObjectRow.TableKey, objRow1, objRow2, objRow3, objRow4, objRow5);

        // 2. Table 2 (assembly)
        var assRow = MakeRow(AssemblyRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 1);   // Type
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 5);   // Class
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 101); // MainPartId = 101
            Encoding.UTF8.GetBytes("COLUMN\0").CopyTo(span[20..]);
        });
        var assSec = MakeSection(AssemblyRow.ExpectedRowSize, AssemblyRow.TableKey, assRow);

        // 3. Table 13 (point)
        var ptRow1 = MakeRow(PointRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            BinaryPrimitives.WriteDoubleLittleEndian(span[8..], 0.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[16..], 0.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[24..], 0.0);
        });
        var ptRow2 = MakeRow(PointRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 2);
            BinaryPrimitives.WriteDoubleLittleEndian(span[8..], 0.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[16..], 0.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[24..], 3000.0);
        });
        var ptRow3 = MakeRow(PointRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 3);
            BinaryPrimitives.WriteDoubleLittleEndian(span[8..], 100.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[16..], 50.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[24..], 500.0);
        });
        var ptSec = MakeSection(PointRow.ExpectedRowSize, PointRow.TableKey, ptRow1, ptRow2, ptRow3);

        // 4. Table 3 (coordsys)
        var csRow = MakeRow(CoordsysRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 10);
            BinaryPrimitives.WriteDoubleLittleEndian(span[8..], 10.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[16..], 20.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[24..], 30.0);
            BinaryPrimitives.WriteDoubleLittleEndian(span[32..], 1.0);
        });
        var csSec = MakeSection(CoordsysRow.ExpectedRowSize, CoordsysRow.TableKey, csRow);

        // 5. Table 50 (stringpool)
        var spRow1 = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            Encoding.UTF8.GetBytes("300\0").CopyTo(span[16..]);
        });
        var spRow2 = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 2);
            Encoding.UTF8.GetBytes("Special Beam\0").CopyTo(span[16..]);
        });
        var spSec = MakeSection(StringPoolRow.ExpectedRowSize, StringPoolRow.TableKey, spRow1, spRow2);

        // 6. Table 44 (partattr)
        var paRow1 = MakeRow(PartAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 201);
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 104);
            Encoding.UTF8.GetBytes("3\0").CopyTo(span[32..]);
            Encoding.UTF8.GetBytes("COLUMN\0").CopyTo(span[54..]);
            Encoding.UTF8.GetBytes("HEA\0").CopyTo(span[116..]);
            BinaryPrimitives.WriteInt32LittleEndian(span[180..], 1); // ParameterStringId = 1 ("300") -> "HEA300"
            Encoding.UTF8.GetBytes("S355JR\0").CopyTo(span[268..]);
            Encoding.UTF8.GetBytes("GALVANIZED\0").CopyTo(span[300..]);
        });
        var paRow2 = MakeRow(PartAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 202);
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 104);
            Encoding.UTF8.GetBytes("4\0").CopyTo(span[32..]);
            Encoding.UTF8.GetBytes("PLATE\0").CopyTo(span[54..]);
            Encoding.UTF8.GetBytes("PL10*200\0").CopyTo(span[116..]);
            BinaryPrimitives.WriteInt32LittleEndian(span[180..], 0);
            Encoding.UTF8.GetBytes("S235JR\0").CopyTo(span[268..]);
        });
        var paSec = MakeSection(PartAttrRow.ExpectedRowSize, PartAttrRow.TableKey, paRow1, paRow2);

        // 7. Table 10 (part)
        var partRow1 = MakeRow(PartRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 101); // Id = 101
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 201); // PartAttrId = 201
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 1);  // StartPointId = 1
            BinaryPrimitives.WriteInt32LittleEndian(span[16..], 2);  // EndPointId = 2
            BinaryPrimitives.WriteInt32LittleEndian(span[24..], 10); // CoordsysAttrId = 10
            BinaryPrimitives.WriteDoubleLittleEndian(span[56..], 3000.0); // Length
        });
        var partRow2 = MakeRow(PartRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 102); // Id = 102
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 202); // PartAttrId = 202
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(span[16..], 3);
            BinaryPrimitives.WriteDoubleLittleEndian(span[56..], 200.0);
        });
        var partSec = MakeSection(PartRow.ExpectedRowSize, PartRow.TableKey, partRow1, partRow2);

        // 8. Numbering
        var partNumRow = MakeRow(PartNumberingRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 101);
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 1);   // StartNumber
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 5);  // FPos = 5
            Encoding.UTF8.GetBytes("C/\0").CopyTo(span[20..]);
        });
        var partNumSec = MakeSection(PartNumberingRow.ExpectedRowSize, PartNumberingRow.TableKey, partNumRow);

        var assNumRow = MakeRow(AssemblyNumberingRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 1);   // StartNumber
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 10); // FPos = 10
            Encoding.UTF8.GetBytes("A/\0").CopyTo(span[28..]);
        });
        var assNumSec = MakeSection(AssemblyNumberingRow.ExpectedRowSize, AssemblyNumberingRow.TableKey, assNumRow);

        // 9. Table 141 (phase)
        var phaseRow1 = MakeRow(ObjectPhaseRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 2); // Phase = 2
        });
        var phaseRow2 = MakeRow(ObjectPhaseRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 101);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 2);
        });
        var phaseSec = MakeSection(ObjectPhaseRow.ExpectedRowSize, ObjectPhaseRow.TableKey, phaseRow1, phaseRow2);

        // 10. Table 107 (bolt) & Table 140 (hole)
        var boltRow = MakeRow(BoltRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 103);
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(span[16..], 3);
        });
        var boltSec = MakeSection(BoltRow.ExpectedRowSize, BoltRow.TableKey, boltRow);

        var holeRow1 = MakeRow(BoltHoleRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 103); // BoltId = 103
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 1);   // No = 1
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 101); // PartId = 101
            BinaryPrimitives.WriteDoubleLittleEndian(span[24..], 15.0); // Length = 15
        });
        var holeRow2 = MakeRow(BoltHoleRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 103); // BoltId = 103
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 2);   // No = 2
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 102); // PartId = 102
            BinaryPrimitives.WriteDoubleLittleEndian(span[24..], 10.0);
        });
        var holeSec = MakeSection(BoltHoleRow.ExpectedRowSize, BoltHoleRow.TableKey, holeRow1, holeRow2);

        // 11. Table 20 (weld)
        var weldRow = MakeRow(WeldingRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 104);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 999); // CommonAttrId
        });
        var weldSec = MakeSection(WeldingRow.ExpectedRowSize, WeldingRow.TableKey, weldRow);

        var weldPartsSec = MakeSection(RelationRow.ExpectedRowSize, 32,
            WeldLink(105, 13, 104, 102),
            WeldLink(106, 13, 104, 999),
            WeldLink(107, 13, 104, 101, 0x0C),
            WeldLink(108, 10, 104, 101),
            WeldLink(109, 13, 102, 104),
            WeldLink(110, 13, 104, 102));
        var moreWeldPartsSec = MakeSection(RelationRow.ExpectedRowSize, 32,
            includeSecondWeldPart ? [WeldLink(111, 13, 104, 101)] : []);
        var unrelatedSec = MakeSection(RelationRow.ExpectedRowSize, 16, WeldLink(112, 13, 104, 101));

        // 12. Attributes (Tables 38, 39, 48, 49)
        var numDefRow = MakeRow(NumAttrAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 501);
            BinaryPrimitives.WriteDoubleLittleEndian(span[8..], 42.5);
            Encoding.UTF8.GetBytes("MY_WEIGHT\0").CopyTo(span[16..]);
        });
        var numDefSec = MakeSection(NumAttrAttrRow.ExpectedRowSize, NumAttrAttrRow.TableKey, numDefRow);

        var numAttrRow = MakeRow(NumAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 501); // AttrId = 501
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 101); // FatherId = 101
        });
        var numAttrSec = MakeSection(NumAttrRow.ExpectedRowSize, NumAttrRow.TableKey, numAttrRow);

        var strDefRow = MakeRow(StrAttrAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 601);
            Encoding.UTF8.GetBytes("USER_NOTE\0").CopyTo(span[8..]);
            BinaryPrimitives.WriteInt32LittleEndian(span[112..], 2); // ValueId = 2 -> "Special Beam"
        });
        var strDefSec = MakeSection(StrAttrAttrRow.ExpectedRowSize, StrAttrAttrRow.TableKey, strDefRow);

        var strAttrRow = MakeRow(StrAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 601); // AttrId = 601
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 101); // FatherId = 101
        });
        var strAttrSec = MakeSection(StrAttrRow.ExpectedRowSize, StrAttrRow.TableKey, strAttrRow);

        // Build a mock Db1Document
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));

        // Feed sections directly through internal builder
        var model = ModelBuilder.BuildFromSections(
            doc,
            [objSec, assSec, ptSec, csSec, spSec, paSec, partSec, partNumSec, assNumSec, phaseSec, boltSec, holeSec, weldSec,
                numDefSec, numAttrSec, strDefSec, strAttrSec, unrelatedSec, weldPartsSec, moreWeldPartsSec]);

        Assert.NotNull(model);
        Assert.Equal(doc.ModelGuid, model.ModelGuid);
        Assert.Same(doc, model.Document);

        // Verify Assembly
        Assert.Single(model.Assemblies);
        var ass = model.Assemblies[0];
        Assert.Equal(100, ass.Id);
        Assert.Equal(assGuid, ass.Guid);
        Assert.Equal("COLUMN", ass.Name);
        Assert.Equal("A/", ass.Prefix);
        Assert.Equal(1, ass.StartNumber);
        Assert.Equal(10, ass.PositionNumber);
        Assert.Equal(2, ass.Phase);
        Assert.Equal("Assembly #100 'COLUMN' Mark=A/10 Parts=2", ass.ToString());

        // Verify Parts & Hierarchy
        Assert.Equal(2, model.Parts.Count);
        var mainPart = model.Parts[0];
        Assert.Equal(101, mainPart.Id);
        Assert.Equal(partGuid, mainPart.Guid);
        Assert.Equal("COLUMN", mainPart.Name);
        Assert.Equal("HEA300", mainPart.Profile);
        Assert.Equal("S355JR", mainPart.Material);
        Assert.Equal("C/", mainPart.Prefix);
        Assert.Equal(1, mainPart.StartNumber);
        Assert.Equal(5, mainPart.PositionNumber);
        Assert.Equal(3, mainPart.Class);
        Assert.Equal("GALVANIZED", mainPart.Finish);
        Assert.Equal(3000.0, mainPart.Length);
        Assert.Equal(2, mainPart.Phase);
        Assert.True(mainPart.IsMainPart);
        Assert.Same(ass, mainPart.Assembly);
        Assert.Same(mainPart, ass.MainPart);

        var secPart = model.Parts[1];
        Assert.Equal(102, secPart.Id);
        Assert.Equal("PL10*200", secPart.Profile);
        Assert.False(secPart.IsMainPart);
        Assert.Same(ass, secPart.Assembly);

        Assert.Equal(2, ass.Parts.Count);
        Assert.Single(ass.Secondaries);
        Assert.Same(secPart, ass.Secondaries[0]);

        // Verify Geometry
        Assert.NotNull(mainPart.StartPoint);
        Assert.Equal(0.0, mainPart.StartPoint.Value.X);
        Assert.Equal(0.0, mainPart.StartPoint.Value.Y);
        Assert.Equal(0.0, mainPart.StartPoint.Value.Z);

        Assert.NotNull(mainPart.EndPoint);
        Assert.Equal(0.0, mainPart.EndPoint.Value.X);
        Assert.Equal(0.0, mainPart.EndPoint.Value.Y);
        Assert.Equal(3000.0, mainPart.EndPoint.Value.Z);

        Assert.NotNull(mainPart.CoordinateSystem);
        Assert.Equal(10.0, mainPart.CoordinateSystem.Value.X);
        Assert.Equal(20.0, mainPart.CoordinateSystem.Value.Y);
        Assert.Equal(30.0, mainPart.CoordinateSystem.Value.Z);

        // Verify Attributes
        Assert.Equal(42.5, mainPart.GetNumericAttribute("MY_WEIGHT"));
        Assert.Equal("Special Beam", mainPart.GetStringAttribute("USER_NOTE"));
        Assert.Null(mainPart.GetStringAttribute("NON_EXISTING"));

        // Verify Bolts
        Assert.Single(model.Bolts);
        var bolt = model.Bolts[0];
        Assert.Equal(103, bolt.Id);
        Assert.Equal(boltGuid, bolt.Guid);
        Assert.Equal(2, bolt.Holes.Count);
        Assert.Equal(2, bolt.ConnectedParts.Count);
        Assert.Contains(mainPart, bolt.ConnectedParts);
        Assert.Contains(secPart, bolt.ConnectedParts);
        Assert.Single(mainPart.Bolts);
        Assert.Same(bolt, mainPart.Bolts[0]);
        Assert.Single(secPart.Bolts);
        Assert.Same(bolt, secPart.Bolts[0]);
        Assert.Single(ass.Bolts);
        Assert.Same(bolt, ass.Bolts[0]);

        // Verify Welds
        Assert.Single(model.Welds);
        var weld = model.Welds[0];
        Assert.Equal(104, weld.Id);
        Assert.Equal(weldGuid, weld.Guid);
        Assert.Equal(999, weld.CommonAttrId);
        Assert.Same(ass, weld.Parent);
        Assert.Same(ass, weld.Assembly);
        Assert.Single(ass.Welds);
        Assert.Same(weld, ass.Welds[0]);
        ModelPart[] expectedConnected = includeSecondWeldPart ? [secPart, mainPart] : [secPart];
        Assert.Equal(expectedConnected, weld.ConnectedParts);
        Assert.Equal(includeSecondWeldPart ? [weld] : Array.Empty<ModelWeld>(), mainPart.Welds);
        Assert.Same(weld, Assert.Single(secPart.Welds));
        using var json = JsonDocument.Parse(model.ToJson());
        var storedWeld = Assert.Single(json.RootElement.GetProperty("welds").EnumerateArray());
        Assert.Equal(expectedConnected.Select(p => p.Id),
            storedWeld.GetProperty("connectedPartIds").EnumerateArray().Select(v => v.GetInt32()));

        // Verify Lookups
        Assert.Same(mainPart, model.FindObject(101));
        Assert.Same(mainPart, model.FindObject(partGuid));
        Assert.Same(mainPart, model.FindPart(101));
        Assert.Null(model.FindPart(9999));
        Assert.Same(ass, model.FindAssembly(100));
        Assert.Same(bolt, model.FindBolt(103));
        Assert.Same(weld, model.FindWeld(104));

        static TableRow WeldLink(int id, int type, int weldId, int partId, byte marker = 4) =>
            MakeRowWithMarker(RelationRow.ExpectedRowSize, marker, span =>
            {
                BinaryPrimitives.WriteInt32LittleEndian(span, id);
                BinaryPrimitives.WriteInt32LittleEndian(span[4..], type);
                BinaryPrimitives.WriteInt32LittleEndian(span[8..], weldId);
                BinaryPrimitives.WriteInt32LittleEndian(span[12..], partId);
            });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesSavedWeldAttributesWithoutChoosingBetweenDuplicateRows(bool duplicate)
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var definition = MakeRow(24, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 100);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], 101);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], 102);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], 103);
            BinaryPrimitives.WriteInt32LittleEndian(body[16..], 105);
        });
        var common = MakeRow(116, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 101);
            BinaryPrimitives.WriteInt32LittleEndian(body[24..], 104);
            BinaryPrimitives.WriteSingleLittleEndian(body[96..], 600);
            BinaryPrimitives.WriteSingleLittleEndian(body[100..], -800);
        });
        var first = MakeRow(104, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 102);
            BinaryPrimitives.WriteSingleLittleEndian(body[8..], 5.25f);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], 10);
        });
        var second = MakeRow(104, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 103);
            BinaryPrimitives.WriteSingleLittleEndian(body[8..], 7.5f);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], 4);
        });
        var text = MakeRow(45, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 104);
            "EXAMPLE"u8.CopyTo(body[16..]);
        });

        var model = ModelBuilder.BuildFromSections(doc,
        [
            MakeSection(24, 20, definition), MakeSection(116, 98, common), MakeSection(45, 50, text),
            MakeSection(104, 46, second, first, second with { Marker = duplicate ? (byte)4 : (byte)0x0C }),
        ]);

        var weld = Assert.Single(model.Welds);
        Assert.Equal(definition.AsWelding(), weld.StoredWelding);
        Assert.Equal(new WeldCommonAttrRow(101, 104, new(600, -800, 0)), weld.StoredCommonAttributes);
        Assert.Equal("EXAMPLE", weld.ReferenceText);
        Assert.Equal(new WeldSeamAttrRow(102, 5.25f, 10), weld.StoredSeam1Attributes);
        Assert.Equal(duplicate ? (WeldSeamAttrRow?)null : new WeldSeamAttrRow(103, 7.5f, 4), weld.StoredSeam2Attributes);

        using var json = JsonDocument.Parse(model.ToJson());
        var saved = Assert.Single(json.RootElement.GetProperty("welds").EnumerateArray());
        Assert.Equal(105, saved.GetProperty("compoundSeam1Id").GetInt32());
        Assert.Equal(103, saved.GetProperty("seam2Id").GetInt32());
        Assert.Equal(5.25, saved.GetProperty("seam1Attributes").GetProperty("size").GetDouble());
        Assert.Equal(!duplicate, saved.TryGetProperty("seam2Attributes", out _));
        Assert.Equal("EXAMPLE", saved.GetProperty("commonAttributes").GetProperty("referenceText").GetString());
    }

    [Fact]
    public void ReportsNonFiniteWeldAttributeOffsets()
    {
        var seam = MakeRow(104, body => BinaryPrimitives.WriteSingleLittleEndian(body[8..], float.NaN));
        var common = MakeRow(116, body => BinaryPrimitives.WriteSingleLittleEndian(body[100..], float.PositiveInfinity));
        Assert.Equal(109L, Assert.Throws<InvalidDataException>(() => seam.AsWeldSeamAttr()).Data[FormatError.OffsetKey]);
        Assert.Equal(201L, Assert.Throws<InvalidDataException>(() => common.AsWeldCommonAttr()).Data[FormatError.OffsetKey]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadsStraightWeldReferenceSegment(bool duplicate)
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var sections = WeldSegmentSections(2, 40003, duplicate, 2);
        var model = ModelBuilder.BuildFromSections(doc, sections);
        var weld = Assert.Single(model.Welds);
        using var json = JsonDocument.Parse(model.ToJson());
        var weldJson = Assert.Single(json.RootElement.GetProperty("welds").EnumerateArray());
        if (duplicate)
        {
            Assert.Null(weld.ReferenceSegment);
            Assert.False(weldJson.TryGetProperty("referenceSegment", out _));
            return;
        }

        Assert.Equal(new ModelWeldSegment(new(106, 202, 304), new(107, 197, 305)), weld.ReferenceSegment);
        var segmentJson = weldJson.GetProperty("referenceSegment");
        Assert.Equal(106, segmentJson.GetProperty("start").GetProperty("x").GetDouble());
        Assert.Equal(197, segmentJson.GetProperty("end").GetProperty("y").GetDouble());
    }

    [Theory]
    [InlineData(3, 40003)]
    [InlineData(2, 40001)]
    public void LeavesUnverifiedWeldPolygonsUnresolved(int count, int relationType)
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, WeldSegmentSections(count, relationType, false, 2));
        Assert.Null(Assert.Single(model.Welds).ReferenceSegment);
    }

    [Theory]
    [InlineData(0, 18, 2, true, false, true)]
    [InlineData(1, 18, 2, true, false, true)]
    [InlineData(2, 18, 2, true, false, false)]
    [InlineData(0, 0, 2, true, false, false)]
    [InlineData(0, 18, double.PositiveInfinity, true, false, false)]
    [InlineData(0, 18, 2, false, false, false)]
    [InlineData(0, 18, 2, true, true, false)]
    public void ResolvesACoordinateWeldOnlyWithoutAPolygonLink(int subtype, double length, double axisY,
        bool twoParts, bool activePolygonLink, bool resolves)
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var baseline = WeldSegmentSections(3, 40003, false, 2, length, axisY);
        var sections = baseline.Where(section => section.Key != RelationRow.TableKey || activePolygonLink).ToList();
        sections.Add(MakeSection(ObjectRow.ExpectedRowSize, ObjectRow.TableKey,
            Object(100, 13, subtype), Object(110, 2, 0), Object(111, 2, 0)));
        sections.Add(MakeSection(PartRow.ExpectedRowSize, PartRow.TableKey, Part(110), Part(111)));
        sections.Add(MakeSection(RelationRow.ExpectedRowSize, RelationRow.ObjectLinkTableKey,
            Link(301, 110, 4), Link(302, 111, twoParts ? (byte)4 : (byte)0x0C)));

        var model = ModelBuilder.BuildFromSections(doc, sections);
        var weld = Assert.Single(model.Welds);
        Assert.Null(weld.ReferenceSegment);
        using var json = JsonDocument.Parse(model.ToJson());
        var record = Assert.Single(json.RootElement.GetProperty("welds").EnumerateArray());
        Assert.False(record.TryGetProperty("referenceSegment", out _));
        if (resolves)
        {
            Assert.Equal(new ModelWeldSegment(new(100, 191, 300), new(100, 209, 300)), weld.CoordinateSegment);
            var stored = record.GetProperty("coordinateSegment");
            Assert.Equal(191, stored.GetProperty("start").GetProperty("y").GetDouble());
            Assert.Equal(209, stored.GetProperty("end").GetProperty("y").GetDouble());
        }
        else
        {
            Assert.Null(weld.CoordinateSegment);
            Assert.False(record.TryGetProperty("coordinateSegment", out _));
        }

        static TableRow Object(int id, int type, int subtype) => MakeRow(ObjectRow.ExpectedRowSize, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            BinaryPrimitives.WriteInt32LittleEndian(body[28..], type);
            BinaryPrimitives.WriteInt32LittleEndian(body[32..], subtype);
        });
        static TableRow Part(int id) => MakeRow(PartRow.ExpectedRowSize, body => BinaryPrimitives.WriteInt32LittleEndian(body, id));
        static TableRow Link(int id, int partId, byte marker) => MakeRowWithMarker(RelationRow.ExpectedRowSize, marker, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], 13);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], partId);
        });
    }

    [Fact]
    public void ReadsSeparateStraightSeamSpansInRelationOrder()
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var baseline = WeldSegmentSections(2, 40003, false, 2);
        var polygonSection = MakeSection(256, 43,
            Seam(201, 1, 0, 20), Seam(202, 2, 20, 12), Seam(203, 2, 8, 0),
            Seam(204, 3, 0, 20), Seam(205, 1, 0, 20));
        var links = MakeSection(60, 16, Link(201), Link(203), Link(202), Link(203), Link(204),
            Link(205) with { Marker = 0x0C });

        var model = ModelBuilder.BuildFromSections(doc, [.. baseline, polygonSection, links]);
        var weld = Assert.Single(model.Welds);
        Assert.NotNull(weld.ReferenceSegment);
        Assert.Equal(
            [new(201, 1, new(new(107, 200, 305), new(109, 220, 311))),
                new(203, 2, new(new(107, 208, 305), new(109, 200, 311))),
                new(202, 2, new(new(107, 220, 305), new(109, 212, 311)))],
            weld.SeamSegments);

        using var json = JsonDocument.Parse(model.ToJson());
        var saved = Assert.Single(json.RootElement.GetProperty("welds").EnumerateArray());
        Assert.Equal([1, 2, 2], saved.GetProperty("seamSegments").EnumerateArray()
            .Select(v => v.GetProperty("seamCode").GetInt32()));

        static TableRow Seam(int id, int code, double from, double to) => MakeRow(256, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], 4);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], code);
            BinaryPrimitives.WriteDoubleLittleEndian(body[16..], from);
            BinaryPrimitives.WriteDoubleLittleEndian(body[24..], -0.25);
            BinaryPrimitives.WriteDoubleLittleEndian(body[32..], 0.5);
            BinaryPrimitives.WriteDoubleLittleEndian(body[40..], to);
            BinaryPrimitives.WriteDoubleLittleEndian(body[96..], 5);
            BinaryPrimitives.WriteDoubleLittleEndian(body[120..], 11);
            BinaryPrimitives.WriteDoubleLittleEndian(body[176..], 7);
            BinaryPrimitives.WriteDoubleLittleEndian(body[200..], 9);
        });

        static TableRow Link(int id) => MakeRow(60, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id + 10);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], 40001);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], id);
        });
    }

    [Fact]
    public void RejectsNonFiniteWeldCoordinatesAtTheirOffset()
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var sections = WeldSegmentSections(2, 40003, false, double.PositiveInfinity);
        var error = Assert.Throws<InvalidDataException>(() => ModelBuilder.BuildFromSections(doc, sections));
        Assert.Equal(117L, error.Data[FormatError.OffsetKey]);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(9)]
    [InlineData(double.NaN)]
    public void ReadsThreeWeldPointsFromTheirAxisColumns(double finalZ)
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var baseline = WeldSegmentSections(2, 40003, false, 2);
        ModelVector3D[] local = [new(2, 3, 4), new(7, -8, 6), new(2, 3, finalZ)];
        var polygon = MakeRow(256, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 201);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], 7);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], 1);
            BinaryPrimitives.WriteDoubleLittleEndian(body[24..], 500);
            for (int i = 0; i < local.Length; i++)
            {
                int slot = 16 + i * 3 * sizeof(double);
                BinaryPrimitives.WriteDoubleLittleEndian(body[slot..], local[i].X);
                BinaryPrimitives.WriteDoubleLittleEndian(body[(slot + 80)..], local[i].Y);
                BinaryPrimitives.WriteDoubleLittleEndian(body[(slot + 160)..], local[i].Z);
            }
        });
        var link = MakeRow(60, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 202);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], 40001);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], 201);
        });
        TableSection[] sections = [.. baseline, MakeSection(256, 43, polygon), MakeSection(60, 16, link)];
        if (!double.IsFinite(finalZ))
        {
            var error = Assert.Throws<InvalidDataException>(() => ModelBuilder.BuildFromSections(doc, sections));
            Assert.Equal(polygon.Offset + 225, error.Data[FormatError.OffsetKey]);
            return;
        }

        var weld = Assert.Single(ModelBuilder.BuildFromSections(doc, sections).Welds);
        Assert.NotNull(weld.ReferenceSegment);
        var path = Assert.IsType<ModelWeldSeamPath>(weld.SeamPath);
        Assert.Equal((201, 1), (path.RecordId, path.SeamCode));
        Assert.Equal([new(104, 202, 303), new(106, 207, 292), new(100 + finalZ, 202, 303)], path.Points);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(6, true)]
    [InlineData(3, false)]
    [InlineData(6, false)]
    public void DecodesPairedWeldPolygonsWithTheirStoredFinalPoint(int continuationCount, bool matching)
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var baseline = WeldSegmentSections(2, 40003, false, 2);
        double[] first = new double[30];
        double[] next = new double[30];
        first[0] = -18;
        first[3] = -10;
        first[6] = 10;
        first[9] = 20;
        first[10] = 7;
        ModelVector3D[] expected;
        if (continuationCount == 3)
        {
            first[19] = 7;
            first[20] = 20;
            first[29] = 20;
            Array.Copy(first, 3, next, 3, 7);
            next[2] = -16;
            next[12] = 7;
            next[22] = 20;
            expected = [new(120, 182, 307), new(100, 190, 300), new(100, 210, 300),
                new(120, 220, 307), new(120, 184, 307)];
        }
        else
        {
            first[13] = -3;
            first[15] = 2;
            first[18] = 4;
            next[2] = 21;
            next[5] = -18;
            next[6] = 10;
            next[9] = 20;
            next[12] = 8;
            next[15] = 7;
            expected = [new(100, 182, 307), new(100, 190, 297), new(100, 210, 302),
                new(100, 220, 304), new(100, 221, 308), new(100, 182, 307)];
        }
        if (!matching) next[6] = 11;

        var model = ModelBuilder.BuildFromSections(doc, [.. baseline,
            MakeSection(256, 43, Row(201, 1, continuationCount, next), Row(201, 0, 10, first)),
            MakeSection(60, 16, Link(201)),
        ]);
        var weld = Assert.Single(model.Welds);
        Assert.NotNull(weld.ReferenceSegment);
        using var json = JsonDocument.Parse(model.ToJson());
        var savedWeld = Assert.Single(json.RootElement.GetProperty("welds").EnumerateArray());
        if (matching)
        {
            var path = Assert.IsType<ModelWeldSeamPath>(weld.SeamPath);
            Assert.Equal((201, 1), (path.RecordId, path.SeamCode));
            Assert.Equal(expected, path.Points);
            var savedPath = savedWeld.GetProperty("seamPath");
            Assert.Equal(201, savedPath.GetProperty("recordId").GetInt32());
            Assert.Equal(expected.Select(p => p.Y),
                savedPath.GetProperty("points").EnumerateArray().Select(point => point.GetProperty("y").GetDouble()));
        }
        else
        {
            Assert.Null(weld.SeamPath);
            Assert.False(savedWeld.TryGetProperty("seamPath", out _));
        }

        static TableRow Row(int id, int layout, int count, double[] values) => MakeRow(256, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], layout);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], count);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], 1);
            for (int i = 0; i < values.Length; i++)
                BinaryPrimitives.WriteDoubleLittleEndian(body[(16 + i * sizeof(double))..], values[i]);
        });
        static TableRow Link(int id) => MakeRow(60, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id + 10);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], 40001);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], id);
        });
    }

    private static IReadOnlyList<TableSection> WeldSegmentSections(int count, int relationType, bool duplicate, double firstX,
        double coordinateLength = 0, double axisY = 1)
    {
        var weld = MakeRow(24, body => BinaryPrimitives.WriteInt32LittleEndian(body, 100));
        var origin = MakeRow(40, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 100);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], 101);
            BinaryPrimitives.WriteDoubleLittleEndian(body[8..], 100);
            BinaryPrimitives.WriteDoubleLittleEndian(body[16..], 200);
            BinaryPrimitives.WriteDoubleLittleEndian(body[24..], 300);
            BinaryPrimitives.WriteDoubleLittleEndian(body[32..], coordinateLength);
        });
        var axes = MakeRow(52, body =>
        {
            BinaryPrimitives.WriteDoubleLittleEndian(body[8..], axisY);
            BinaryPrimitives.WriteDoubleLittleEndian(body[40..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(body[48..], 101);
        });
        var polygon = MakeRow(256, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 102);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], count);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], 773);
            BinaryPrimitives.WriteDoubleLittleEndian(body[16..], firstX);
            BinaryPrimitives.WriteDoubleLittleEndian(body[24..], -3);
            BinaryPrimitives.WriteDoubleLittleEndian(body[96..], 4);
            BinaryPrimitives.WriteDoubleLittleEndian(body[104..], 5);
            BinaryPrimitives.WriteDoubleLittleEndian(body[176..], 6);
            BinaryPrimitives.WriteDoubleLittleEndian(body[184..], 7);
        });
        var relation = MakeRow(60, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 103);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], relationType);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], 102);
        });
        return [MakeSection(24, 20, weld), MakeSection(40, 3, origin), MakeSection(52, 47, axes),
            MakeSection(256, 43, polygon), MakeSection(60, 16, relation,
                relation with { Marker = duplicate ? (byte)4 : (byte)0x0C })];
    }

    [SkippableFact]
    public void RealModelsDecodeObjectModelCorrectly()
    {
        var files = TestFiles.FindAll(".db1", ".bak").Where(f => TdbFile.DetectKind(f) == TdbFileKind.Db1).ToList();
        if (files.Count == 0) throw TestFiles.Missing("model database files");

        foreach (string file in files)
        {
            var doc = (Db1Document)TdbFile.Open(file);
            var model = doc.ReadModel();

            Assert.NotNull(model);
            Assert.Equal(doc.ModelGuid, model.ModelGuid);
            Assert.Same(doc, model.Document);

            // Objects
            Assert.Equal(model.Objects.Count, model.Objects.Select(o => o.Id).Distinct().Count());
            foreach (var obj in model.Objects)
            {
                Assert.True(obj.Id > 0);
                Assert.Same(obj, model.FindObject(obj.Id));
                if (obj.Guid != Guid.Empty)
                    Assert.Same(obj, model.FindObject(obj.Guid));
            }

            // Assemblies
            foreach (var a in model.Assemblies)
            {
                Assert.True(a.Id > 0);
                Assert.NotNull(a.Name);
                Assert.Same(a, model.FindAssembly(a.Id));
                Assert.Same(a, model.FindObject(a.Id));

                if (a.MainPart != null)
                {
                    Assert.Same(a, a.MainPart.Assembly);
                    Assert.True(a.MainPart.IsMainPart);
                    Assert.Contains(a.MainPart, a.Parts);
                }

                foreach (var sec in a.Secondaries)
                {
                    Assert.Same(a, sec.Assembly);
                    Assert.False(sec.IsMainPart);
                    Assert.Contains(sec, a.Parts);
                }

                foreach (var b in a.Bolts)
                    Assert.True(b.ConnectedParts.Any(p => p.Assembly == a) || b.Assembly == a);

                foreach (var w in a.Welds)
                    Assert.True(w.Assembly == a || w.Parent == a);
            }

            // Parts
            foreach (var p in model.Parts)
            {
                Assert.True(p.Id > 0);
                Assert.NotNull(p.Name);
                Assert.NotNull(p.Profile);
                Assert.NotNull(p.Material);
                Assert.Same(p, model.FindPart(p.Id));
                Assert.Same(p, model.FindObject(p.Id));

                if (p.Assembly != null)
                    Assert.Contains(p, p.Assembly.Parts);

                if (p.StartPoint.HasValue)
                {
                    var pt = p.StartPoint.Value;
                    Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y) && double.IsFinite(pt.Z));
                }
                if (p.EndPoint.HasValue)
                {
                    var pt = p.EndPoint.Value;
                    Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y) && double.IsFinite(pt.Z));
                }

                foreach (var b in p.Bolts)
                    Assert.Contains(p, b.ConnectedParts);
                foreach (var weld in p.Welds)
                    Assert.Contains(p, weld.ConnectedParts);
            }

            // Bolts
            foreach (var b in model.Bolts)
            {
                Assert.True(b.Id > 0);
                Assert.Same(b, model.FindBolt(b.Id));
                Assert.Same(b, model.FindObject(b.Id));

                foreach (var h in b.Holes)
                {
                    if (h.Part != null)
                        Assert.Contains(h.Part, b.ConnectedParts);
                }
            }

            // Welds
            foreach (var w in model.Welds)
            {
                Assert.True(w.Id > 0);
                Assert.Same(w, model.FindWeld(w.Id));
                Assert.Same(w, model.FindObject(w.Id));
                Assert.Equal(w.ConnectedParts.Count, w.ConnectedParts.Select(p => p.Id).Distinct().Count());
                foreach (var part in w.ConnectedParts)
                    Assert.Contains(w, part.Welds);
            }
        }
    }

    [Fact]
    public void PourObjectsReadActiveDetailsAndSavedMemberIds()
    {
        var guid = Guid.NewGuid();
        var section = MakeSection(72, 1, MakeRow(72, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, 31);
            guid.TryWriteBytes(body[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(body[28..], 90);
        }));
        var details = MakeSection(90, 100,
            MakeRowWithMarker(90, 0x0C, body => BinaryPrimitives.WriteInt32LittleEndian(body, 31)),
            MakeRow(90, body =>
            {
                BinaryPrimitives.WriteInt32LittleEndian(body, 31);
                BinaryPrimitives.WriteInt32LittleEndian(body[4..], 42);
                Encoding.UTF8.GetBytes("Опора\0unused").CopyTo(body[46..]);
            }));
        var links = MakeSection(60, 16,
            Link(4, 99, 42, 31),
            Link(4, 99, 14, 31),
            Link(4, 99, 42, 31),
            Link(4, 99, 0, 31),
            Link(0x0C, 99, 43, 31),
            Link(4, 99, 44, 32),
            Link(4, 99, 31, 45),
            Link(4, 98, 46, 31));

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [section, details, links]);

        var pour = Assert.Single(model.PourObjects);
        Assert.Same(pour, model.FindPourObject(31));
        Assert.Same(pour, model.FindObject(guid));
        Assert.Equal(42, pour.Class);
        Assert.Equal("Опора", pour.PourType);
        Assert.Equal<int>([42, 14], pour.RelatedObjectIds);

        using var json = System.Text.Json.JsonDocument.Parse(model.ToJson());
        Assert.Equal(1, json.RootElement.GetProperty("counts").GetProperty("pourObjects").GetInt32());
        var exported = json.RootElement.GetProperty("pourObjects")[0];
        Assert.Equal(42, exported.GetProperty("class").GetInt32());
        Assert.Equal("Опора", exported.GetProperty("pourType").GetString());
        Assert.Equal<int>([42, 14], exported.GetProperty("relatedObjectIds").EnumerateArray().Select(id => id.GetInt32()));

        static TableRow Link(byte marker, int type, int member, int owner) => MakeRowWithMarker(60, marker, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], type);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], member);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], owner);
        });
    }

    [Fact]
    public void PourUnitsResolveReciprocalLinksAndExposeStoredMembers()
    {
        byte[] payload = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Body(72, (0, 31), (28, 90)), 1, 1),
                (4, Body(72, (0, 32), (28, 90)), 1, 1),
                (4, Body(72, (0, 33), (28, 90)), 1, 1),
                (4, Body(72, (0, 41), (28, 101)), 1, 1),
                (4, Body(72, (0, 42), (28, 101)), 1, 1)),
            Synthetic.Db1Section(16, 60, [1],
                (4, Body(60, (4, 99), (8, 71), (12, 31)), 1, 1),
                (4, Body(60, (4, 99), (8, 72), (12, 31)), 1, 1)),
            Synthetic.Db1Section(100, 90, [1],
                (4, Body(90, (0, 31), (20, 41)), 1, 1),
                (4, Body(90, (0, 32), (20, 42)), 1, 1),
                (4, Body(90, (0, 33), (20, 43)), 1, 1)),
            Synthetic.Db1Section(135, 70, [1],
                (12, Body(70, (0, 41), (4, 32)), 1, 2),
                (4, Body(70, (0, 41), (4, 31)), 2, 2),
                (4, Body(70, (0, 42), (4, 31)), 1, 1)));
        using var stream = new MemoryStream(Synthetic.Gzip(payload));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();

        Assert.Equal(2, model.PourUnits.Count);
        var unit = model.FindPourUnit(41)!;
        var pour = model.FindPourObject(31)!;
        Assert.Same(model.FindObject(41), unit);
        Assert.Equal(41, pour.PourUnitId);
        Assert.Same(unit, pour.PourUnit);
        Assert.Equal(31, unit.PourObjectId);
        Assert.Same(pour, unit.PourObject);
        Assert.Equal<int>([71, 72], unit.RelatedObjectIds);
        Assert.Null(model.FindObject(71));
        Assert.Equal(new ModelObject(41, Guid.Empty, 101, 0, 0, null, null).IfcGuid, unit.IfcGuid);

        Assert.Equal(42, model.FindPourObject(32)!.PourUnitId);
        Assert.Null(model.FindPourObject(32)!.PourUnit);
        Assert.Equal(43, model.FindPourObject(33)!.PourUnitId);
        Assert.Null(model.FindPourObject(33)!.PourUnit);
        Assert.Equal(31, model.FindPourUnit(42)!.PourObjectId);
        Assert.Null(model.FindPourUnit(42)!.PourObject);
        Assert.Empty(model.FindPourUnit(42)!.RelatedObjectIds);

        using var json = System.Text.Json.JsonDocument.Parse(model.ToJson());
        var root = json.RootElement;
        Assert.Equal(2, root.GetProperty("counts").GetProperty("pourUnits").GetInt32());
        Assert.Equal(41, root.GetProperty("pourObjects")[0].GetProperty("pourUnitId").GetInt32());
        Assert.Equal(31, root.GetProperty("pourUnits")[0].GetProperty("pourObjectId").GetInt32());

        static byte[] Body(int length, params (int Offset, int Value)[] fields)
        {
            var body = new byte[length];
            foreach (var (offset, value) in fields)
                BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(offset), value);
            return body;
        }
    }

    [Fact]
    public void PourDetailsRequireAUniqueRecordAndATerminatedType()
    {
        var section = MakeSection(72, 1, Object(31, 0), Object(32, 0), Object(33, 0), Object(34, 1));
        var details = MakeSection(90, 100, Details(31), Details(31), Details(32), Details(34));

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [section, details]);

        Assert.Equal(3, model.PourObjects.Count);
        Assert.Null(model.FindPourObject(31)!.Class);
        Assert.Null(model.FindPourObject(31)!.PourType);
        Assert.Equal(0, model.FindPourObject(32)!.Class);
        Assert.Null(model.FindPourObject(32)!.PourType);
        Assert.Null(model.FindPourObject(33)!.Class);
        Assert.Empty(model.FindPourObject(33)!.RelatedObjectIds);
        Assert.IsType<ModelObject>(model.FindObject(34));
        Assert.Equal(new ModelObject(33, Guid.Empty, 90, 0, 0, null, null).IfcGuid, model.FindPourObject(33)!.IfcGuid);

        static TableRow Object(int id, int subtype) => MakeRow(72, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            BinaryPrimitives.WriteInt32LittleEndian(body[28..], 90);
            BinaryPrimitives.WriteInt32LittleEndian(body[32..], subtype);
        });

        static TableRow Details(int id) => MakeRow(90, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            body[46..].Fill((byte)'A');
        });
    }

    [Fact]
    public void DeletedRowsAreExcludedFromModelWhileRetainedInLowLevelApi()
    {
        var activeGuid = Guid.NewGuid();
        var deletedGuid = Guid.NewGuid();

        // Row 1: Active object (Id = 1, Marker = 0x04)
        var activeRow = MakeRowWithMarker(ObjectRow.ExpectedRowSize, 0x04, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            activeGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 1); // Part
        });

        // Row 2: Deleted object (Id = 2, Marker = 0x0C)
        var deletedRow = MakeRowWithMarker(ObjectRow.ExpectedRowSize, 0x0C, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 2);
            deletedGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 1); // Part
        });

        // Row 3: Superseded/deleted version of Id = 1 (Marker = 0x0C)
        var oldRow = MakeRowWithMarker(ObjectRow.ExpectedRowSize, 0x0C, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            Guid.NewGuid().TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 99);
        });

        var section = MakeSection(ObjectRow.ExpectedRowSize, ObjectRow.TableKey, oldRow, activeRow, deletedRow);

        // Low-level API retains all 3 rows
        var allDecoded = section.AsObjects();
        Assert.Equal(3, allDecoded.Count);

        // High-level ModelBuilder only includes active rows
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [section]);

        Assert.Single(model.Objects);
        var obj = model.Objects[0];
        Assert.Equal(1, obj.Id);
        Assert.Equal(activeGuid, obj.Guid);
        Assert.Equal(1, obj.Type);
        Assert.Null(model.FindObject(2));
    }

    [Fact]
    public void StringPoolFollowsChainsAndReconstructsMultiByteUtf8AcrossChunks()
    {
        // Chunk 1: 28 ASCII bytes + 0xD0 (first byte of 2-byte UTF-8 Cyrillic character 'Д')
        var chunk1Bytes = new byte[29];
        for (int i = 0; i < 28; i++) chunk1Bytes[i] = (byte)('A' + (i % 26));
        chunk1Bytes[28] = 0xD0;

        var spRow1 = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);  // Id = 1
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 2);  // NextId = 2
            chunk1Bytes.CopyTo(span[16..]);
        });

        // Chunk 2: 0x94 (second byte of 'Д') + "оска\0"
        var chunk2Bytes = new byte[29];
        chunk2Bytes[0] = 0x94;
        Encoding.UTF8.GetBytes("оска\0").CopyTo(chunk2Bytes.AsSpan(1));

        var spRow2 = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 2);  // Id = 2
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], -1); // NextId = -1 (terminating)
            chunk2Bytes.CopyTo(span[16..]);
        });

        var spSec = MakeSection(StringPoolRow.ExpectedRowSize, StringPoolRow.TableKey, spRow1, spRow2);

        // StrAttrAttr row referencing string pool chunk 1
        var strDefRow = MakeRow(StrAttrAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 10);
            Encoding.UTF8.GetBytes("ATTR_NAME\0").CopyTo(span[8..]);
            BinaryPrimitives.WriteInt32LittleEndian(span[112..], 1); // ValueId = 1
        });
        var strDefSec = MakeSection(StrAttrAttrRow.ExpectedRowSize, StrAttrAttrRow.TableKey, strDefRow);

        var strAttrRow = MakeRow(StrAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 10); // AttrId = 10
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100); // FatherId = 100
        });
        var strAttrSec = MakeSection(StrAttrRow.ExpectedRowSize, StrAttrRow.TableKey, strAttrRow);

        var objRow = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
        });
        var objSec = MakeSection(ObjectRow.ExpectedRowSize, ObjectRow.TableKey, objRow);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [objSec, spSec, strDefSec, strAttrSec]);

        var obj = model.FindObject(100);
        Assert.NotNull(obj);
        Assert.NotNull(obj.StringAttributes);
        string expectedPrefix = new string([.. chunk1Bytes[..28].Select(b => (char)b)]);
        Assert.Equal(expectedPrefix + "Доска", obj.StringAttributes["ATTR_NAME"]);
    }

    [Fact]
    public void StringPoolReconstructsMultiByteUtf8WhenContinuationChunkPrecedesHeadChunk()
    {
        // Continuation chunk 302 appears FIRST in row order, but starts with UTF-8 continuation byte 0x94.
        // Head chunk 301 appears SECOND, ending with 0xD0 (leading byte of 'Д').
        var chunk1Bytes = new byte[29];
        for (int i = 0; i < 28; i++) chunk1Bytes[i] = (byte)('A' + (i % 26));
        chunk1Bytes[28] = 0xD0;

        var spRowHead = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 301);  // Id = 301
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 302);  // NextId = 302
            chunk1Bytes.CopyTo(span[16..]);
        });

        var chunk2Bytes = new byte[29];
        chunk2Bytes[0] = 0x94;
        Encoding.UTF8.GetBytes("оска\0").CopyTo(chunk2Bytes.AsSpan(1));

        var spRowCont = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 302);  // Id = 302
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], -1);   // NextId = -1 (terminating)
            chunk2Bytes.CopyTo(span[16..]);
        });

        // Continuation row precedes head row in section
        var spSec = MakeSection(StringPoolRow.ExpectedRowSize, StringPoolRow.TableKey, spRowCont, spRowHead);

        var strDefRow = MakeRow(StrAttrAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 10);
            Encoding.UTF8.GetBytes("ATTR_NAME\0").CopyTo(span[8..]);
            BinaryPrimitives.WriteInt32LittleEndian(span[112..], 301); // ValueId = 301 (head)
        });
        var strDefSec = MakeSection(StrAttrAttrRow.ExpectedRowSize, StrAttrAttrRow.TableKey, strDefRow);

        var strAttrRow = MakeRow(StrAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 10);
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100);
        });
        var strAttrSec = MakeSection(StrAttrRow.ExpectedRowSize, StrAttrRow.TableKey, strAttrRow);

        var objRow = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
        });
        var objSec = MakeSection(ObjectRow.ExpectedRowSize, ObjectRow.TableKey, objRow);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [objSec, spSec, strDefSec, strAttrSec]);

        var obj = model.FindObject(100);
        Assert.NotNull(obj);
        Assert.NotNull(obj.StringAttributes);
        string expectedPrefix = new string([.. chunk1Bytes[..28].Select(b => (char)b)]);
        Assert.Equal(expectedPrefix + "Доска", obj.StringAttributes["ATTR_NAME"]);
    }

    [Fact]
    public void StringPoolCycleThrowsInvalidDataException()
    {
        var spRow1 = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 2); // NextId = 2
        });
        var spRow2 = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 2);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 1); // NextId = 1 (cycle)
        });
        var spSec = MakeSection(StringPoolRow.ExpectedRowSize, StringPoolRow.TableKey, spRow1, spRow2);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        Assert.Throws<InvalidDataException>(() => ModelBuilder.BuildFromSections(doc, [spSec]));
    }

    [Fact]
    public void StringPoolMissingLinkThrowsInvalidDataException()
    {
        var spRow1 = MakeRow(StringPoolRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 999); // NextId = 999 (missing)
        });
        var spSec = MakeSection(StringPoolRow.ExpectedRowSize, StringPoolRow.TableKey, spRow1);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        Assert.Throws<InvalidDataException>(() => ModelBuilder.BuildFromSections(doc, [spSec]));
    }

    [Theory]
    [InlineData("BM/")]
    [InlineData("")]
    public void ModelUsesTheNumberingEntryLinkForPartsAndAssemblies(string storedPrefix)
    {
        // ObjectRow for Part (Id = 200)
        var objRow = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 200);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 1); // Part
        });
        var objSec = MakeSection(ObjectRow.ExpectedRowSize, ObjectRow.TableKey, objRow);

        var partRow = MakeRow(PartRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 200);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 20); // PartAttrId = 20
        });
        var partSec = MakeSection(PartRow.ExpectedRowSize, PartRow.TableKey, partRow);

        var paRow = MakeRow(PartAttrRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 20);
            "CONFIGURED"u8.CopyTo(span[32..]);
        });
        var paSec = MakeSection(PartAttrRow.ExpectedRowSize, PartAttrRow.TableKey, paRow);

        var objNumSec = MakeSection(ObjectNumberingRow.ExpectedRowSize, ObjectNumberingRow.TableKey,
            NumberingLink(200, 777), NumberingLink(300, 888));

        // Table 94: PartNumberingRow with Id = 777
        var partNumRow = MakeRow(PartNumberingRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 777); // Id = 777
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 50);  // StartNumber = 50
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 12); // FPos = 12
            Encoding.UTF8.GetBytes(storedPrefix).CopyTo(span[20..]);
        });
        var partNumSec = MakeSection(PartNumberingRow.ExpectedRowSize, PartNumberingRow.TableKey, partNumRow);

        var assemblyRow = MakeRow(AssemblyRow.ExpectedRowSize, span =>
            BinaryPrimitives.WriteInt32LittleEndian(span, 300));
        var assSec = MakeSection(AssemblyRow.ExpectedRowSize, AssemblyRow.TableKey, assemblyRow);
        var assemblyNumRow = MakeRow(AssemblyNumberingRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span, 888);
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 40);
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 41);
            Encoding.UTF8.GetBytes("AS").CopyTo(span[28..]);
        });
        var assNumSec = MakeSection(AssemblyNumberingRow.ExpectedRowSize, AssemblyNumberingRow.TableKey, assemblyNumRow);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [objSec, partSec, paSec, objNumSec, partNumSec, assSec, assNumSec]);

        var part = Assert.Single(model.Parts);
        Assert.Equal(200, part.Id);
        Assert.Equal(storedPrefix, part.Prefix);
        Assert.Equal(50, part.StartNumber);
        Assert.Equal(12, part.PositionNumber);
        Assert.Equal(61, part.FabricationPositionNumber);
        Assert.Equal(storedPrefix + "61", part.Mark);

        var assembly = Assert.Single(model.Assemblies);
        Assert.Equal(300, assembly.Id);
        Assert.Equal("AS", assembly.Prefix);
        Assert.Equal(40, assembly.StartNumber);
        Assert.Equal(41, assembly.PositionNumber);

        static TableRow NumberingLink(int obj, int entry) => MakeRow(ObjectNumberingRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span, obj);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 900);
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], entry);
        });
    }

    [Fact]
    public void WeldParentResolvesFromGenericComponent()
    {
        var assGuid = Guid.NewGuid();
        var compGuid = Guid.NewGuid();
        var weldGuid = Guid.NewGuid();

        // Assembly (Id = 100)
        var objAss = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
            assGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 2); // Assembly
        });
        var assRow = MakeRow(AssemblyRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
        });
        var assSec = MakeSection(AssemblyRow.ExpectedRowSize, AssemblyRow.TableKey, assRow);

        // Generic Component/Connection (Id = 300, Type = 3, AssemblyId = 100)
        var objComp = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 300);
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100); // AssemblyId = 100
            compGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 3); // Type = 3 (Component/Connection)
        });

        // Weld (Id = 400, ParentId = 300)
        var objWeld = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 400);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 300); // ParentId = 300
            weldGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 13); // Weld
        });
        var objSec = MakeSection(ObjectRow.ExpectedRowSize, ObjectRow.TableKey, objAss, objComp, objWeld);

        var weldRow = MakeRow(WeldingRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 400);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], 55);
        });
        var weldSec = MakeSection(WeldingRow.ExpectedRowSize, WeldingRow.TableKey, weldRow);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [objSec, assSec, weldSec]);

        Assert.Single(model.Welds);
        var weld = model.Welds[0];
        Assert.Equal(400, weld.Id);
        Assert.Empty(weld.ConnectedParts);
        Assert.NotNull(weld.Parent);
        Assert.Equal(300, weld.Parent.Id);
        Assert.Equal(compGuid, weld.Parent.Guid);
        Assert.NotNull(weld.Assembly);
        Assert.Equal(100, weld.Assembly.Id);
    }

    [Fact]
    public void PreservesAssemblyMembershipForCrossAssemblyBoltsAndWeldParents()
    {
        const int assembly1 = 100;
        const int assembly2 = 200;
        var objects = MakeSection(72, 1,
            Object(assembly1, 1), Object(assembly2, 1),
            Object(101, 2, assembly1), Object(102, 2, assembly1), Object(201, 2, assembly2),
            Object(301, 9), Object(302, 9, assembly1), Object(303, 9, assembly1),
            Object(401, 13, assembly2, 101), Object(402, 13, parentId: 101),
            Object(403, 13, parentId: assembly2), Object(404, 13, 999, 999));
        var assemblyRows = MakeSection(92, 2, Assembly(assembly1, 102), Assembly(assembly2, 201));
        var partRows = MakeSection(64, 10, Id(64, 101), Id(64, 102), Id(64, 201));
        var boltRows = MakeSection(24, 107, Id(24, 301), Id(24, 302), Id(24, 303));
        var weldRows = MakeSection(24, 20, Id(24, 401), Id(24, 402), Id(24, 403), Id(24, 404));
        var holes = MakeSection(48, 140, Hole(301, 1, 101), Hole(301, 2, 201), Hole(301, 3, 201),
            Hole(302, 1, 102), Hole(302, 2, 201));

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [objects, assemblyRows, partRows, boltRows, weldRows, holes]);
        var first = model.FindAssembly(assembly1)!;
        var second = model.FindAssembly(assembly2)!;

        Assert.Equal([101, 102], first.Parts.Select(p => p.Id));
        Assert.Same(model.FindPart(102), first.MainPart);
        Assert.Equal([101], first.Secondaries.Select(p => p.Id));
        Assert.Equal([301, 302, 303], first.Bolts.Select(b => b.Id));
        Assert.Equal([301, 302], second.Bolts.Select(b => b.Id));
        Assert.Equal([301, 302], model.FindPart(201)!.Bolts.Select(b => b.Id));
        Assert.Null(model.FindBolt(301)!.Assembly);
        Assert.Equal([101, 201], model.FindBolt(301)!.ConnectedParts.Select(p => p.Id));
        Assert.Same(first, model.FindBolt(302)!.Assembly);

        Assert.Equal([402], first.Welds.Select(w => w.Id));
        Assert.Equal([401, 403], second.Welds.Select(w => w.Id));
        Assert.Same(model.FindPart(101), model.FindWeld(401)!.Parent);
        Assert.Same(second, model.FindWeld(401)!.Assembly);
        Assert.Same(first, model.FindWeld(402)!.Assembly);
        Assert.Same(second, model.FindWeld(403)!.Parent);
        Assert.Null(model.FindWeld(404)!.Assembly);
        Assert.Null(model.FindWeld(404)!.Parent);

        static TableRow Id(int size, int id) =>
            MakeRow(size, body => BinaryPrimitives.WriteInt32LittleEndian(body, id));

        static TableRow Object(int id, int type, int assemblyId = 0, int parentId = 0) => MakeRow(72, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], parentId);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], assemblyId);
            BinaryPrimitives.WriteInt32LittleEndian(body[28..], type);
        });

        static TableRow Assembly(int id, int mainPartId) => MakeRow(92, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            BinaryPrimitives.WriteInt32LittleEndian(body[12..], mainPartId);
        });

        static TableRow Hole(int boltId, int number, int partId) => MakeRow(48, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, boltId);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], number);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], partId);
        });
    }

    [Fact]
    public void BuildsNestedAssembliesAndKeepsUnresolvedParentIds()
    {
        (int Id, int Parent)[] rows = [(300, 200), (400, 100), (200, 100), (100, 100), (500, 999), (800, 600),
            (700, 600), (600, 700)];
        var objects = MakeSection(72, 1, rows.Select(entry => MakeRow(72, body =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(body, entry.Id);
            BinaryPrimitives.WriteInt32LittleEndian(body[4..], entry.Id);
            BinaryPrimitives.WriteInt32LittleEndian(body[8..], entry.Parent);
            BinaryPrimitives.WriteInt32LittleEndian(body[28..], 1);
        })).ToArray());
        var assemblies = MakeSection(92, 2, rows.Select(entry => MakeRow(92, body =>
            BinaryPrimitives.WriteInt32LittleEndian(body, entry.Id))).ToArray());
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [objects, assemblies]);

        var root = model.FindAssembly(100)!;
        var child = model.FindAssembly(200)!;
        var orphan = model.FindAssembly(500)!;
        Assert.Null(root.ParentAssemblyId);
        Assert.Equal(root.Id, root.AssemblyId);
        Assert.Equal([400, 200], root.Subassemblies.Select(assembly => assembly.Id));
        Assert.Same(root, child.ParentAssembly);
        Assert.Equal(child.Id, child.AssemblyId);
        Assert.Same(model.FindAssembly(300), Assert.Single(child.Subassemblies));
        Assert.Equal(999, orphan.ParentAssemblyId);
        Assert.Null(orphan.ParentAssembly);

        var cycleMember = model.FindAssembly(600)!;
        Assert.Equal(700, cycleMember.ParentAssemblyId);
        Assert.Null(cycleMember.ParentAssembly);
        Assert.Null(model.FindAssembly(700)!.ParentAssembly);
        Assert.Same(cycleMember, model.FindAssembly(800)!.ParentAssembly);
        Assert.Same(model.FindAssembly(800), Assert.Single(cycleMember.Subassemblies));

        using var json = JsonDocument.Parse(model.ToJson());
        var records = json.RootElement.GetProperty("assemblies").EnumerateArray()
            .ToDictionary(record => record.GetProperty("id").GetInt32());
        Assert.Equal([400, 200], records[100].GetProperty("subassemblyIds").EnumerateArray().Select(record => record.GetInt32()));
        Assert.Equal(100, records[200].GetProperty("parentAssemblyId").GetInt32());
        Assert.Equal(999, records[500].GetProperty("parentAssemblyId").GetInt32());
        Assert.Equal(700, records[600].GetProperty("parentAssemblyId").GetInt32());
    }

    [Fact]
    public void ReadsTheMainReinforcementAndItsAssemblyWithoutAHostPart()
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementDb1(inAssembly: true));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var assembly = Assert.Single(model.Assemblies);
        var reinforcement = Assert.Single(model.Reinforcements);

        Assert.Same(reinforcement, Assert.Single(assembly.Reinforcements));
        Assert.Same(reinforcement, assembly.MainObject);
        Assert.Equal(reinforcement.Id, assembly.MainObjectId);
        Assert.Same(assembly, reinforcement.Assembly);
        Assert.Null(assembly.MainPart);
        Assert.Null(reinforcement.Host);
        Assert.Null(reinforcement.HostId);

        using var json = JsonDocument.Parse(model.ToJson());
        var savedAssembly = Assert.Single(json.RootElement.GetProperty("assemblies").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, savedAssembly.GetProperty("mainPartId").ValueKind);
        Assert.Equal(reinforcement.Id, savedAssembly.GetProperty("mainObjectId").GetInt32());
        Assert.Equal(reinforcement.Id, Assert.Single(savedAssembly.GetProperty("reinforcementIds").EnumerateArray()).GetInt32());
    }

    [Fact]
    public void AssemblyWithUnresolvedMainPartLeavesMainPartNull()
    {
        var assGuid = Guid.NewGuid();
        var partGuid = Guid.NewGuid();

        var objAss = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
            assGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 2);
        });

        // Assembly points to MainPartId = 999 which does NOT exist
        var assRow = MakeRow(AssemblyRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 100);
            BinaryPrimitives.WriteInt32LittleEndian(span[12..], 999); // MainPartId = 999 (missing)
            Encoding.UTF8.GetBytes("GIRDER\0").CopyTo(span[20..]);
        });
        var assSec = MakeSection(AssemblyRow.ExpectedRowSize, AssemblyRow.TableKey, assRow);

        // Child part in this assembly (Id = 101)
        var objPart = MakeRow(ObjectRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 101);
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], 100); // AssemblyId = 100
            partGuid.TryWriteBytes(span[12..], bigEndian: true, out _);
            BinaryPrimitives.WriteInt32LittleEndian(span[28..], 1);
        });
        var objSec = MakeSection(ObjectRow.ExpectedRowSize, ObjectRow.TableKey, objAss, objPart);

        var partRow = MakeRow(PartRow.ExpectedRowSize, span =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[0..], 101);
        });
        var partSec = MakeSection(PartRow.ExpectedRowSize, PartRow.TableKey, partRow);

        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = ModelBuilder.BuildFromSections(doc, [objSec, assSec, partSec]);

        Assert.Single(model.Assemblies);
        var ass = model.Assemblies[0];
        Assert.Null(ass.MainPart);
        Assert.Null(ass.MainObject);
        Assert.Equal(999, ass.MainObjectId);
        Assert.Single(ass.Parts);
        Assert.Single(ass.Secondaries);
        Assert.Equal(101, ass.Secondaries[0].Id);
    }
}
