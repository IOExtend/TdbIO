using System.Buffers.Binary;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class DbvTests
{
    private static InvalidDataException Fails(byte[] data) => Assert.Throws<InvalidDataException>(() => DbvDocument.Create(data));

    private static byte[] Patch(byte[] data, int at, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        return data;
    }

    [Fact]
    public void FileWithoutSectionsIsRead()
    {
        var parts = new DbvParts();
        byte[] data = parts.Build();
        var doc = DbvDocument.Create(data);

        Assert.Equal(TdbFileKind.Dbv, doc.Kind);
        Assert.Empty(doc.Warnings);
        Assert.Equal("Abc", doc.Name);
        Assert.Equal(new uint[] { 1, 7, 0, 0, 0, 1 }, doc.Prologue);
        Assert.Equal(new uint[] { 0, 1, 13, 3 }, doc.ListHeader);
        Assert.Equal(2, doc.GuidRecords.Count);
        Assert.Equal(new DbvGuidRecord(100, 1, new Guid("03020100-0504-0706-0809-0a0b0c0d0e0f")), doc.GuidRecords[0]);
        Assert.Equal(new DbvGuidRecord(1, 2, new Guid("43424140-4544-4746-4849-4a4b4c4d4e4f")), doc.GuidRecords[1]);
        Assert.Equal(0x400u, doc.BaseOffset);
        Assert.Equal(7u, doc.DomainId);
        Assert.Equal(3u, doc.Generation);
        Assert.Equal(0x440u, doc.CurrentOffset);
        Assert.Equal(0x420u, doc.LastEventOffset);
        Assert.Equal(new[] { new DbvC9Record(0, 1, 0, -1), new DbvC9Record(0, 1, 0, -1) }, doc.C9Records);
        Assert.Empty(doc.Sections);
        Assert.Equal(data, doc.Payload.ToArray());

        // The layout docs/public-api.md gives for the numbers without a property, checked against the reader's offsets.
        uint Word(int at) => BinaryPrimitives.ReadUInt32LittleEndian(doc.Payload.Span[at..]);
        int raw = 52 + doc.Name.Length + 24 * doc.GuidRecords.Count;
        int tail = raw + 12 + 8 * (int)Word(raw + 8);
        Assert.Equal(doc.BaseOffset, Word(raw));
        Assert.Equal(doc.CurrentOffset, Word(tail + 4));
        Assert.Equal(doc.LastEventOffset, Word(tail + 16));
    }

    [Fact]
    public void FileWithSectionsIsRead()
    {
        var parts = new DbvParts
        {
            Sections = [DbvSection(4, [1, 0], (1, Counting(4), 0x401, 0x402), (1, Counting(4, 4), 0x403, 0x403)), DbvSection(2, [1])],
        };
        byte[] data = parts.Build();
        var doc = DbvDocument.Create(data);

        Assert.Empty(doc.Warnings);
        Assert.Equal(2, doc.Sections.Count);
        Assert.Equal(parts.SectionsOffset, doc.Sections[0].Offset);
        Assert.Equal(new[] { 0, 1 }, doc.Sections.Select(s => s.Ordinal));
        Assert.Equal(data.Length, doc.Sections[1].End);
        var row = doc.Sections[0].Rows[1];
        Assert.Equal((byte)1, row.Marker);
        Assert.Equal(Counting(4, 4), row.Body.ToArray());
        Assert.Equal((0x403L, 0x403L), (row.A, row.B));
    }

    [Theory]
    [InlineData("EnvModelOptions", (byte)0x01)]
    [InlineData("EnvModelOptions", (byte)0x04)]
    [InlineData("EnvDrawingOptions", (byte)0x01)]
    [InlineData("EnvDrawingOptions", (byte)0x04)]
    public void ReadsBothStoredValuesOfEachKnownOptionLayout(string name, byte marker)
    {
        byte[] boolean = OptionBody(86, "OPTION_SWITCH");
        boolean[72] = 1;
        byte[] integer = OptionBody(98, "OPTION_COUNT");
        BinaryPrimitives.WriteInt32LittleEndian(integer.AsSpan(72), -40);
        BinaryPrimitives.WriteInt32LittleEndian(integer.AsSpan(76), 75);
        byte[] real = OptionBody(114, "OPTION_DISTANCE");
        BinaryPrimitives.WriteDoubleLittleEndian(real.AsSpan(72), 2.25);
        BinaryPrimitives.WriteDoubleLittleEndian(real.AsSpan(80), -5.125);
        byte[] text = OptionBody(2130, "OPTION_TEXT");
        text[72] = 0xE9;
        text[74] = 0x41;
        Ascii("second").CopyTo(text, 1096);

        var parts = new DbvParts
        {
            Name = name,
            Prologue = [1, 2, 0, 0, 0, 1],
            Sections =
            [
                DbvSection(98, OptionDescriptors(12), (marker, integer, 0x415, 0x419)),
                DbvSection(86, OptionDescriptors(10), (marker, boolean, 0x41B, 0x41B)),
                DbvSection(2130, OptionDescriptors(10), (marker, text, 0x420, 0x420)),
                DbvSection(114, OptionDescriptors(12), (marker, real, 0x421, 0x425)),
            ],
        };
        using var stream = new MemoryStream(Gzip(parts.Build()));
        var doc = Assert.IsType<DbvDocument>(TdbFile.Open(stream, options: new TdbReadOptions { TextEncoding = System.Text.Encoding.Latin1 }));
        var entries = doc.ReadOptions().ToArray();
        Assert.DoesNotContain(doc.Warnings, warning => warning.Contains("row type", StringComparison.Ordinal));
        Assert.Equal(4, entries.Length);
        Assert.Equal(new DbvOption<int>(doc.Sections[0].Rows[0], "OPTION_COUNT", 0x411, -40, 75), entries[0]);
        Assert.Equal(new DbvOption<bool>(doc.Sections[1].Rows[0], "OPTION_SWITCH", 0x411, true, false), entries[1]);
        Assert.Equal(new DbvOption<string>(doc.Sections[2].Rows[0], "OPTION_TEXT", 0x411, "é", "second"), entries[2]);
        Assert.Equal(new DbvOption<double>(doc.Sections[3].Rows[0], "OPTION_DISTANCE", 0x411, 2.25, -5.125), entries[3]);
        Assert.Equal(0x41, entries[2].Row.Body.Span[74]);
    }

    [Fact]
    public void OtherDomainsAndUnrecognizedOptionRowsStayRaw()
    {
        byte[] body = OptionBody(86, "OPTION_SWITCH");
        var parts = new DbvParts
        {
            Name = "Environment",
            Prologue = [1, 3, 0, 0, 0, 1],
            Sections = [DbvSection(86, OptionDescriptors(10), (1, body, 0x401, 0x401))],
        };
        Assert.Empty(DbvDocument.Create(parts.Build()).ReadOptions());

        parts.Name = "EnvDrawingOptions";
        Assert.Empty(DbvDocument.Create(parts.Build()).ReadOptions());

        parts.Prologue = [1, 2, 0, 0, 0, 1];
        var wrongDescriptors = OptionDescriptors(10);
        wrongDescriptors[3] = 1;
        parts.Sections =
        [
            DbvSection(86, wrongDescriptors, (1, body, 0x401, 0x401)),
            DbvSection(86, OptionDescriptors(10), (2, body, 0x402, 0x402)),
        ];
        var doc = DbvDocument.Create(parts.Build());
        Assert.Equal(2, doc.Sections.Count);
        Assert.Empty(doc.ReadOptions());
        Assert.All(doc.Sections, section => Assert.Equal(body, Assert.Single(section.Rows).Body.ToArray()));
    }

    [Theory]
    [InlineData(4, 0, 4)]
    [InlineData(6, 255, 6)]
    [InlineData(72, 2, 72)]
    [InlineData(73, 2, 73)]
    public void BadOptionFieldsFailOnEnumerationWithTheirAbsoluteOffset(int position, byte value, int errorField)
    {
        byte[] body = OptionBody(86, "OPTION_SWITCH");
        body[position] = value;
        var parts = new DbvParts
        {
            Name = "EnvModelOptions",
            Prologue = [1, 2, 0, 0, 0, 1],
            Sections = [DbvSection(86, OptionDescriptors(10), (1, body, 0x401, 0x401))],
        };
        var doc = DbvDocument.Create(parts.Build());
        var row = Assert.Single(Assert.Single(doc.Sections).Rows);
        var options = doc.ReadOptions();
        var error = Assert.Throws<InvalidDataException>(() => options.ToArray());

        Assert.Equal(row.Offset + 1 + errorField, error.Offset);
        Assert.Equal(body, row.Body.ToArray());
    }

    private static byte[] OptionBody(int width, string name)
    {
        byte[] body = new byte[width];
        BinaryPrimitives.WriteUInt32LittleEndian(body, 0x411);
        Ascii(name).CopyTo(body, 4);
        return body;
    }

    private static uint[] OptionDescriptors(int count)
    {
        uint[] result = new uint[count];
        result[0] = result[1] = 1;
        return result;
    }

    [Theory]
    [InlineData((byte)0x01)]
    [InlineData((byte)0x04)]
    public void ReadsEnvironmentAttributeSchemaAndResolvesForwardLinks(byte marker)
    {
        byte[] select = AttributeBody(104, 120, "PICK_CODE", "j_pick");
        BinaryPrimitives.WriteInt32LittleEndian(select.AsSpan(88), -8);
        BinaryPrimitives.WriteUInt32LittleEndian(select.AsSpan(100), 160);
        byte[] factor = AttributeBody(116, 121, "USER_FACTOR");
        BinaryPrimitives.WriteUInt32LittleEndian(factor.AsSpan(112), 161);
        byte[] named = AttributeBody(172, 122, "USER_NAME");
        BinaryPrimitives.WriteUInt32LittleEndian(named.AsSpan(168), 162);
        named[25] = 0xE9;
        byte[] choice = new byte[77];
        Concat(Le32(150u), Le32(120u), Le32(1u), Le32(unchecked((uint)-8))).CopyTo(choice, 0);
        Ascii("j_other").CopyTo(choice, 16);
        var parts = new DbvParts
        {
            Name = "Environment",
            Prologue = [1, 3, 0, 0, 0, 1],
            Sections =
            [
                DbvSection(12, [1, 1, 1, 1], (marker, Concat(Le32(140u), Le32(100u), Le32(120u)), 0x402, 0x403),
                    (marker, Concat(Le32(141u), Le32(100u), Le32(121u)), 0x404, 0x404),
                    (marker, Concat(Le32(142u), Le32(100u), Le32(122u)), 0x405, 0x405)),
                DbvSection(77, [1, 1, 1, 0, 0, 0], (marker, choice, 0x406, 0x406)),
                DbvSection(25, [1, 1, 0], (marker, AttributeBody(25, 100, "example_object"), 0x408, 0x408)),
                DbvSection(104, [1, 1, 0, 0, 0, 0, 0, 1], (marker, select, 0x409, 0x409)),
                DbvSection(116, [1, 1, 0, 0, 0, 0, 0, 1], (marker, factor, 0x410, 0x410)),
                DbvSection(172, [1, 1, 0, 0, 0, 1], (marker, named, 0x411, 0x411)),
                DbvSection(32, [1, 1, 0, 0, 0, 0, 0, 0, 0],
                    (marker, AttributeSettingsBody(161, 1, 31), 0x412, 0x412),
                    (marker, AttributeSettingsBody(160, 0, 1), 0x413, 0x413),
                    (marker, AttributeSettingsBody(162, 2, 2), 0x414, 0x414)),
                DbvSection(32, [1, 1, 0, 0, 0, 0, 0, 0, 1], (marker, new byte[32], 0x415, 0x415)),
                DbvSection(25, [1, 0, 0], (marker, new byte[25], 0x416, 0x416)),
            ],
        };
        using var stream = new MemoryStream(Gzip(parts.Build()));
        var doc = Assert.IsType<DbvDocument>(TdbFile.Open(stream, options: new TdbReadOptions { TextEncoding = System.Text.Encoding.Latin1 }));
        var schema = Assert.IsType<DbvAttributeSchema>(doc.ReadAttributeSchema());

        Assert.Equal(new DbvAttributeObjectType(doc.Sections[2].Rows[0], 100, "example_object"), Assert.Single(schema.ObjectTypes));
        Assert.Equal(
            [
                new DbvAttributeDefinition(doc.Sections[3].Rows[0], 120, "PICK_CODE", "j_pick", -8),
                new DbvAttributeDefinition(doc.Sections[4].Rows[0], 121, "USER_FACTOR", "", null),
                new DbvAttributeDefinition(doc.Sections[5].Rows[0], 122, "USER_NAME", "é", null),
            ],
            schema.Definitions);
        Assert.Equal(new uint?[] { 160, 161, 162 }, schema.Definitions.Select(definition => definition.SettingsId));
        Assert.Equal(
            [
                new DbvAttributeSettings(doc.Sections[6].Rows[0], 161, 31, true),
                new DbvAttributeSettings(doc.Sections[6].Rows[1], 160, 1, false),
                new DbvAttributeSettings(doc.Sections[6].Rows[2], 162, 2, null),
            ],
            schema.Settings);
        Assert.Equal(
            [
                new DbvAttributeAssignment(doc.Sections[0].Rows[0], 140, 100, 120),
                new DbvAttributeAssignment(doc.Sections[0].Rows[1], 141, 100, 121),
                new DbvAttributeAssignment(doc.Sections[0].Rows[2], 142, 100, 122),
            ],
            schema.Assignments);
        Assert.Equal(new DbvAttributeChoice(doc.Sections[1].Rows[0], 150, 120, 1, -8, "j_other"), Assert.Single(schema.Choices));
        Assert.Equal(schema.Choices[0], schema.FindDefaultChoice(120));
        Assert.Null(schema.FindDefaultChoice(121));
        Assert.Single(doc.Sections[^1].Rows);
        Assert.DoesNotContain(doc.Warnings, warning => warning.Contains("row type", StringComparison.Ordinal));
        Assert.Empty(doc.ReadOptions());
    }

    [Theory]
    [InlineData(-1, false, 151u)]
    [InlineData(5, false, 152u)]
    [InlineData(2, false, null)]
    [InlineData(-1, true, null)]
    public void FindsOnlyUniqueDefaultChoiceByStoredCode(int defaultCode, bool duplicate, uint? expectedId)
    {
        byte[] definition = AttributeBody(104, 120, "USER_STATE");
        BinaryPrimitives.WriteInt32LittleEndian(definition.AsSpan(88), defaultCode);
        var choices = new List<(byte, byte[], uint, uint)>
        {
            (1, ChoiceBody(152, 120, 2, 5), 0x401, 0x401),
            (1, ChoiceBody(151, 120, 0, -1), 0x402, 0x402),
        };
        if (duplicate)
            choices.Add((1, ChoiceBody(153, 120, 3, -1), 0x403, 0x403));

        var parts = new DbvParts
        {
            Name = "Environment",
            Prologue = [1, 3, 0, 0, 0, 1],
            Sections =
            [
                DbvSection(77, [1, 1, 1, 0, 0, 0], choices.ToArray()),
                DbvSection(104, [1, 1, 0, 0, 0, 0, 0, 1], (1, definition, 0x404, 0x404)),
            ],
        };
        var schema = Assert.IsType<DbvAttributeSchema>(DbvDocument.Create(parts.Build()).ReadAttributeSchema());
        Assert.Equal(expectedId, schema.FindDefaultChoice(120)?.Id);
        Assert.Null(schema.FindDefaultChoice(999));
        Assert.Equal(choices.Count, schema.Choices.Count);
    }

    private static byte[] ChoiceBody(uint id, uint attributeId, uint index, int code)
    {
        var body = new byte[77];
        Concat(Le32(id), Le32(attributeId), Le32(index), Le32(unchecked((uint)code))).CopyTo(body, 0);
        return body;
    }

    [Theory]
    [InlineData(999u, 120u, 5, "unknown object type")]
    [InlineData(100u, 999u, 9, "unknown definition")]
    public void AttributeAssignmentsReportTheOffsetOfAnUnresolvedReference(uint objectType, uint attribute, int fieldOffset, string message)
    {
        var parts = new DbvParts
        {
            Name = "Environment",
            Prologue = [1, 3, 0, 0, 0, 1],
            Sections =
            [
                DbvSection(25, [1, 1, 0], (1, AttributeBody(25, 100, "example_object"), 0x401, 0x401)),
                DbvSection(104, [1, 1, 0, 0, 0, 0, 0, 1], (1, AttributeBody(104, 120, "PICK_CODE", "j_pick"), 0x402, 0x402)),
                DbvSection(12, [1, 1, 1, 1], (1, Concat(Le32(140u), Le32(objectType), Le32(attribute)), 0x403, 0x403)),
            ],
        };
        var doc = DbvDocument.Create(parts.Build());
        var error = Assert.Throws<InvalidDataException>(() => doc.ReadAttributeSchema());
        Assert.Equal(doc.Sections[2].Rows[0].Offset + fieldOffset, error.Offset);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void AttributeChoicesMustReferenceAnOptionDefinition()
    {
        var choice = new byte[77];
        Concat(Le32(150u), Le32(121u)).CopyTo(choice, 0);
        var parts = new DbvParts
        {
            Name = "Environment",
            Prologue = [1, 3, 0, 0, 0, 1],
            Sections =
            [
                DbvSection(116, [1, 1, 0, 0, 0, 0, 0, 1], (1, AttributeBody(116, 121, "USER_FACTOR", ""), 0x401, 0x401)),
                DbvSection(77, [1, 1, 1, 0, 0, 0], (1, choice, 0x403, 0x403)),
            ],
        };
        var doc = DbvDocument.Create(parts.Build());
        var error = Assert.Throws<InvalidDataException>(() => doc.ReadAttributeSchema());
        Assert.Equal(doc.Sections[1].Rows[0].Offset + 5, error.Offset);
        Assert.Contains("unknown option definition", error.Message);
    }

    [Fact]
    public void AttributeSchemaIsOnlyRecognizedInTheEnvironmentDomain()
    {
        Assert.Null(DbvDocument.Create(new DbvParts { Name = "Environment" }.Build()).ReadAttributeSchema());
        Assert.Null(DbvDocument.Create(new DbvParts { Name = "Unknown", Prologue = [1, 3, 0, 0, 0, 1] }.Build()).ReadAttributeSchema());
        var doc = DbvDocument.Create(new DbvParts { Name = "Environment", Prologue = [1, 3, 0, 0, 0, 1] }.Build());
        var schema = Assert.IsType<DbvAttributeSchema>(doc.ReadAttributeSchema());
        Assert.Empty(schema.ObjectTypes);
        Assert.Empty(schema.Definitions);
        Assert.Empty(schema.Assignments);
        Assert.Empty(schema.Choices);
        Assert.Empty(schema.Settings);
    }

    [Fact]
    public void DefinitionsCanHaveMissingOrUnresolvedSettings()
    {
        byte[] unlinked = AttributeBody(104, 120, "USER_STATE");
        byte[] unresolved = AttributeBody(116, 121, "USER_FACTOR");
        BinaryPrimitives.WriteUInt32LittleEndian(unresolved.AsSpan(112), 500);
        var parts = new DbvParts
        {
            Name = "Environment",
            Prologue = [1, 3, 0, 0, 0, 1],
            Sections =
            [
                DbvSection(104, [1, 1, 0, 0, 0, 0, 0, 1], (1, unlinked, 0x401, 0x401)),
                DbvSection(116, [1, 1, 0, 0, 0, 0, 0, 1], (1, unresolved, 0x402, 0x402)),
                DbvSection(32, [1, 1, 0, 0, 0, 0, 0, 0, 0], (2, AttributeSettingsBody(500, 1, 31), 0x403, 0x403)),
            ],
        };
        var schema = Assert.IsType<DbvAttributeSchema>(DbvDocument.Create(parts.Build()).ReadAttributeSchema());
        Assert.Equal(new uint?[] { null, 500 }, schema.Definitions.Select(definition => definition.SettingsId));
        Assert.Empty(schema.Settings);
    }

    private static byte[] AttributeSettingsBody(uint id, uint specialFlag, uint valueTypeCode)
    {
        var body = new byte[32];
        BinaryPrimitives.WriteUInt32LittleEndian(body, id);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8), specialFlag);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(20), valueTypeCode);
        return body;
    }

    private static byte[] AttributeBody(int width, uint id, string name, string label = "")
    {
        var body = new byte[width];
        BinaryPrimitives.WriteUInt32LittleEndian(body, id);
        Ascii(name).CopyTo(body, 4);
        Ascii(label).CopyTo(body, 25);
        return body;
    }

    [Fact]
    public void TransactionStepsUseSignedAdjustmentsAndUnsignedCounter()
    {
        var parts = new DbvParts
        {
            B = 0xF0000000,
            L1 = [1, 2, 1],
            L2 = [32, -64, 32],
            Sections = [DbvSection(4, [1], (1, Counting(4), 0xF0000001, 0xF000005F))],
        };
        using var stream = new MemoryStream(Gzip(parts.Build()));
        var doc = Assert.IsType<DbvDocument>(TdbFile.Open(stream));
        var steps = doc.ReadTransactionSteps();

        Assert.Equal(
            [
                new DbvTransactionStep(1, 0xF0000000, 0xF0000000),
                new DbvTransactionStep(2, 0xF0000000, 0xF0000060),
                new DbvTransactionStep(1, 0xF0000060, 0xF0000060),
            ],
            steps);
        var row = Assert.Single(Assert.Single(doc.Sections).Rows);
        var step = Assert.Single(steps, step => step.StartTimeId <= row.A && row.B < step.NextTimeId);
        Assert.Equal(2u, step.GuidRecordIndex);
        Assert.Equal(doc.GuidRecords[1].Index, step.GuidRecordIndex);
    }

    [Fact]
    public void EmptyTransactionStepListsAreReadable()
    {
        var doc = DbvDocument.Create(new DbvParts { Records = [], L1 = [], L2 = [] }.Build());
        Assert.Empty(doc.ReadTransactionSteps());
    }

    [Theory]
    [InlineData(1, 6u, 1)] // C denotes an unknown layout
    [InlineData(3, 0u, 3)] // 1-based GUID index
    [InlineData(3, 3u, 3)] // no such GUID record
    [InlineData(5, 31u, 5)] // adjustment must be divisible by 32
    [InlineData(5, 0u, 8)] // the steps no longer reach T[1]
    [InlineData(8, 0x460u, 8)] // T[1] changed by a full nominal step
    public void InvalidTransactionStepListsFailOnlyWhenRequested(int word, uint value, int errorWord)
    {
        var parts = new DbvParts { Sections = [DbvSection(4, [1])] };
        var doc = DbvDocument.Create(Patch(parts.Build(), parts.BOffset + word * 4, value));

        Assert.Single(doc.Sections);
        var error = Assert.Throws<InvalidDataException>(() => doc.ReadTransactionSteps());
        Assert.Equal(parts.BOffset + errorWord * 4, error.Offset);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("Ab")]
    [InlineData("Abcde")]
    [InlineData("Ab cd~")]
    public void NamesOfAnyLengthLeaveTheRestUnaligned(string name)
    {
        var parts = new DbvParts { Name = name, Sections = [DbvSection(1, [1], (1, [9], 0x401, 0x401))] };
        var doc = DbvDocument.Create(parts.Build());
        Assert.Equal(name, doc.Name);
        Assert.Equal(parts.SectionsOffset, doc.Sections[0].Offset);
        Assert.Empty(doc.Warnings);
    }

    [Fact]
    public void FileWithoutItsLastByteThrows()
    {
        byte[] data = new DbvParts { Sections = [DbvSection(4, [1]), DbvSection(8, [1, 0])] }.Build();
        var e = Fails(data[..^1]);
        Assert.Equal(data.Length - 1, e.Offset);
        Assert.Contains("section 1", e.Message);
    }

    [Fact]
    public void WrongSignatureOrShortDataThrows()
    {
        byte[] data = new DbvParts().Build();
        data[3] = (byte)'A';
        Assert.Contains("not a DBV@", Fails(data).Message);
        Assert.Equal(0, Fails(Concat(Ascii("DBV@"), Le32(1u), new byte[44])).Offset);
        Assert.Contains("not a DBV@", Fails([]).Message);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1000u)]
    [InlineData(uint.MaxValue)]
    public void NameLengthOutOfRangeThrows(uint length)
    {
        var e = Fails(Patch(new DbvParts().Build(), 4, length));
        Assert.Equal(4, e.Offset);
        Assert.Contains("name length", e.Message);
    }

    [Theory]
    [InlineData("A\u001FB")]
    [InlineData("A\u007FB")]
    [InlineData("AéB")]
    [InlineData("A\0B")]
    public void NonPrintableNameThrows(string name)
    {
        var e = Fails(new DbvParts { Name = name }.Build());
        Assert.Equal(9, e.Offset);
        Assert.Contains("printable", e.Message);
    }

    [Fact]
    public void MissingListMarkerThrows()
    {
        var parts = new DbvParts { Marker = 0xDBCEC0BD };
        var e = Fails(parts.Build());
        Assert.Equal(parts.MarkerOffset, e.Offset);
        Assert.Contains("unsupported DBV@ layout", e.Message);
    }

    [Fact]
    public void RecordCountWordZeroThrows()
    {
        var parts = new DbvParts { Records = [], ListHeader = [0, 1, 13, 0], T = [0, 0x400, 0, 0, 0x3E0, 2], L1 = [], L2 = [] };
        Assert.Equal(parts.MarkerOffset + 16, Fails(parts.Build()).Offset);
    }

    [Fact]
    public void RecordCountWordOneMeansNoRecords()
    {
        var doc = DbvDocument.Create(new DbvParts { Records = [] }.Build());
        Assert.Empty(doc.GuidRecords);
        // The reader fails the whole file when the tail word T[0] differs from the record count word A[3], so a
        // successful read implies T[0] = 1 here.
        Assert.Equal(1u, doc.ListHeader[3]);
    }

    [Fact]
    public void RecordsPastTheEndThrow()
    {
        var parts = new DbvParts { ListHeader = [0, 1, 13, uint.MaxValue] };
        var e = Fails(parts.Build());
        Assert.Equal(parts.MarkerOffset + 20, e.Offset);
        Assert.Contains("GUID records", e.Message);
    }

    [Fact]
    public void RecordIndexOutOfOrderThrows()
    {
        var parts = new DbvParts();
        parts.Records[1] = (1, 3, Counting(16));
        var e = Fails(parts.Build());
        Assert.Equal(parts.MarkerOffset + 20 + 24 + 4, e.Offset);
        Assert.Contains("index", e.Message);
    }

    [Fact]
    public void ListsPastTheEndThrow()
    {
        var parts = new DbvParts();
        var e = Fails(Patch(parts.Build(), parts.BOffset + 8, 0x7FFFFFFF));
        Assert.Equal(parts.BOffset, e.Offset);
        Assert.Contains("lists", e.Message);
    }

    [Fact]
    public void FirstTWordDifferentFromRecordCountWordThrows()
    {
        var parts = new DbvParts();
        parts.T = parts.DefaultT;
        parts.T[0] = 9;
        var e = Fails(parts.Build());
        Assert.Equal(parts.TOffset, e.Offset);
        Assert.Contains("T[0]", e.Message);
    }

    [Fact]
    public void C9RecordWithoutMarkerThrows()
    {
        var parts = new DbvParts();
        parts.C9[1] = (0xDBCEC0C8, [0, 1, 0, -1]);
        var e = Fails(parts.Build());
        Assert.Equal(parts.TOffset + 24 + 20, e.Offset);
        Assert.Contains("C9", e.Message);
    }

    [Fact]
    public void C9CountLargerThanTheDataThrows()
    {
        var parts = new DbvParts();
        parts.T = parts.DefaultT;
        parts.T[5] = 3;
        var e = Fails(parts.Build());
        Assert.Equal(parts.TOffset + 20, e.Offset);
        Assert.Contains("T[5]", e.Message);
    }

    [Fact]
    public void BytesAfterTheC9RecordsMustBeSections()
    {
        var parts = new DbvParts { Sections = [[0, 0, 0, 0]] };
        var e = Fails(parts.Build());
        Assert.Equal(parts.SectionsOffset, e.Offset);
        Assert.Contains("section 0", e.Message);
    }

    [Theory]
    [InlineData("P0")]
    [InlineData("P2")]
    [InlineData("P5")]
    [InlineData("A0")]
    [InlineData("A1")]
    [InlineData("A2")]
    [InlineData("C")]
    [InlineData("T1")]
    [InlineData("T2")]
    [InlineData("T3")]
    [InlineData("T4")]
    [InlineData("R")]
    [InlineData("RowType")]
    public void UnusualValuesAreKeptWithAWarning(string field)
    {
        var parts = new DbvParts { Name = "Secret" };
        switch (field)
        {
            case "P0": parts.Prologue[0] = 2; break;
            case "P2": parts.Prologue[2] = 1; break;
            case "P5": parts.Prologue[5] = 0; break;
            case "A0": parts.ListHeader = [1, 1, 13, 3]; break;
            case "A1": parts.ListHeader = [0, 2, 13, 3]; break;
            case "A2": parts.ListHeader = [0, 1, 14, 3]; break;
            case "C": parts.C = 6; break;
            case "T1": parts.T = [3, 0x500, 0, 0, 0x4E0, 2]; break;
            case "T2": parts.T = [3, 0x440, 1, 0, 0x420, 2]; break;
            case "T3": parts.T = [3, 0x440, 0, 1, 0x420, 2]; break;
            case "T4": parts.T = [3, 0x440, 0, 0, 0x400, 2]; break;
            case "R": parts.C9[0] = (0xDBCEC0C9, [0, 1, 0, -2]); break;
            case "RowType": parts.Sections = [DbvSection(1, [1], (3, [0], 0x401, 0x401))]; break;
        }
        var doc = DbvDocument.Create(parts.Build());
        string warning = Assert.Single(doc.Warnings);
        Assert.Contains("offset 0x", warning);
        Assert.DoesNotContain("Secret", warning);
        if (field == "R") Assert.Equal(-2, doc.C9Records[0].R3);
    }

    [Fact]
    public void GzipWrappedFileIsDetectedAndUnpacked()
    {
        byte[] data = new DbvParts { Sections = [DbvSection(4, [1])] }.Build();
        byte[] file = Synthetic.Gzip(data);
        Assert.Equal(TdbFileKind.Dbv, KindDetector.FromRaw(file, null));
        Assert.Equal(TdbFileKind.Unknown, KindDetector.FromRaw(data, null));
        var doc = DbvDocument.Create(TdbIO.Internal.Gzip.Unpack(file, 1 << 20));
        Assert.Single(doc.Sections);
    }
}
