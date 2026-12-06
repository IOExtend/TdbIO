using System.Text;

namespace TdbIO;

/// <summary>One row of a <see cref="TableSection"/>: a marker byte, the raw body and two trailing numbers representing
/// transaction TimeIds.</summary>
/// <param name="Offset">The offset of the marker byte in the data that holds the section.</param>
/// <param name="Marker">The marker byte; never 0. In <c>.db1</c> files it indicates active (<c>0x04</c>) or deleted/superseded
/// (<c>0x0C</c>) status; in DBV@ files it is a non-zero row status/type.</param>
/// <param name="Body">The <see cref="TableSection.RowSize"/> body bytes, raw.</param>
/// <param name="A">The first number after the body: the creation transaction TimeId (signed 32-bit in <c>.db1</c> files,
/// unsigned in DBV@ files). Also accessible via <see cref="CreationTimeId"/>.</param>
/// <param name="B">The second transaction TimeId, read like <see cref="A"/>. It can record a later write on an active
/// row or removal or replacement on a deleted row. Also accessible via <see cref="DeletionTimeId"/>.</param>
public readonly record struct TableRow(long Offset, byte Marker, ReadOnlyMemory<byte> Body, long A, long B)
{
    /// <summary>The creation transaction TimeId when this row was inserted (<see cref="A"/>).</summary>
    public long CreationTimeId => A;

    /// <summary>The second transaction TimeId (<see cref="B"/>). For a deleted row it records removal or replacement.
    /// An active row can store its creation TimeId or a later write TimeId. Use <see cref="IsDeleted"/> to determine
    /// the saved row status.</summary>
    public long DeletionTimeId => B;

    /// <summary>True if this row has the active marker (<c>0x04</c>) in <c>.db1</c> files.</summary>
    public bool IsActive => Marker == 0x04;

    /// <summary>True if this row has the deleted or superseded marker (<c>0x0C</c>) in <c>.db1</c> files.</summary>
    public bool IsDeleted => Marker == 0x0C;

    /// <summary>The encoding the typed decoders (<see cref="AsPart"/>, <see cref="AsPartAttr"/> and the others) read the
    /// text values of this row with: the <see cref="TdbReadOptions.TextEncoding"/> the file was opened with, or null to
    /// choose it from the bytes. Each value is then ASCII or UTF-8 when its bytes are, else code page 1251 or 1252, chosen
    /// once for the whole file from all such values of the typed tables. The text of a model is single-byte in the code
    /// page of the system that saved it, so a value with bytes from 0x80 is not an error; a byte the chosen encoding does
    /// not define is.</summary>
    public Encoding? TextEncoding => Text?.Encoding;

    /// <summary>The text rule of the file the row was read from; null for a row built by a caller.</summary>
    internal Internal.RowText? Text { get; init; }

    /// <summary>True when both rows have the same offset, marker, body, numbers after the body and text rule. Each read
    /// of the sections builds its own text rule, so the rule is compared by its values, not by reference.</summary>
    public bool Equals(TableRow other) =>
        Offset == other.Offset && Marker == other.Marker && Body.Equals(other.Body) && A == other.A && B == other.B
        && Equals(TextEncoding, other.TextEncoding) && Text?.CodePage == other.Text?.CodePage;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Offset, Marker, Body, A, B, TextEncoding, Text?.CodePage);

    /// <summary>Decodes the row body as an <see cref="ObjectRow"/> (table 1, size 72).</summary>
    public ObjectRow AsObject() => ObjectRow.Decode(this);

    /// <summary>Decodes the row body as an <see cref="AssemblyRow"/> (table 2, size 92).</summary>
    public AssemblyRow AsAssembly() => AssemblyRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="CoordsysRow"/> (table 3, size 40).</summary>
    public CoordsysRow AsCoordsys() => CoordsysRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="PartRow"/> (table 10, size 64).</summary>
    public PartRow AsPart() => PartRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="PartGeometryNodeRow"/> (table 127, size 24).</summary>
    public PartGeometryNodeRow AsPartGeometryNode() => PartGeometryNodeRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="GeometryPointListRow"/> (table 36, size 456).</summary>
    public GeometryPointListRow AsGeometryPointList() => GeometryPointListRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="PointRow"/> (table 13, size 32).</summary>
    public PointRow AsPoint() => PointRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="GridDefinitionRow"/> (table 14, size 6288).</summary>
    public GridDefinitionRow AsGridDefinition() => GridDefinitionRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="RelationRow"/> (table 16, size 60).</summary>
    public RelationRow AsRelation() => RelationRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="WeldingRow"/> (table 20, size 24).</summary>
    public WeldingRow AsWelding() => WeldingRow.Decode(this);

    /// <summary>Decodes the row body as saved weld seam attributes (table 46, size 104).</summary>
    public WeldSeamAttrRow AsWeldSeamAttr() => WeldSeamAttrRow.Decode(this);

    /// <summary>Decodes the row body as saved common weld attributes (table 98, size 116).</summary>
    public WeldCommonAttrRow AsWeldCommonAttr() => WeldCommonAttrRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="DrawingRow"/> (table 27, size 256).</summary>
    public DrawingRow AsDrawing() => DrawingRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="NumAttrRow"/> (table 38, size 24).</summary>
    public NumAttrRow AsNumAttr() => NumAttrRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="StrAttrRow"/> (table 39, size 24).</summary>
    public StrAttrRow AsStrAttr() => StrAttrRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="PartAttrRow"/> (table 44, size 372).</summary>
    public PartAttrRow AsPartAttr() => PartAttrRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="CoordsysAxesRow"/> (table 47, size 52).</summary>
    public CoordsysAxesRow AsCoordsysAxes() => CoordsysAxesRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="NumAttrAttrRow"/> (table 48, size 44).</summary>
    public NumAttrAttrRow AsNumAttrAttr() => NumAttrAttrRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="StrAttrAttrRow"/> (table 49, size 120).</summary>
    public StrAttrAttrRow AsStrAttrAttr() => StrAttrAttrRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="StringPoolRow"/> (table 50, size 45).</summary>
    public StringPoolRow AsStringPool() => StringPoolRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="ReferenceModelRow"/> (table 55, size 361).</summary>
    /// <exception cref="ArgumentException">The body has a different size.</exception>
    /// <exception cref="InvalidDataException">A stored text field or base point GUID is invalid.</exception>
    public ReferenceModelRow AsReferenceModel() => ReferenceModelRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="PartNumberingRow"/> (table 94, size 68).</summary>
    public PartNumberingRow AsPartNumbering() => PartNumberingRow.Decode(this);

    /// <summary>Decodes the row body as an <see cref="AssemblyNumberingRow"/> (table 95, size 76).</summary>
    public AssemblyNumberingRow AsAssemblyNumbering() => AssemblyNumberingRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="ReinforcementNumberingRow"/> (table 96, size 44).</summary>
    public ReinforcementNumberingRow AsReinforcementNumbering() => ReinforcementNumberingRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="ReinforcementSpliceRow"/> (table 78, size 52).</summary>
    public ReinforcementSpliceRow AsReinforcementSplice() => ReinforcementSpliceRow.Decode(Body.Span);

    /// <summary>Decodes the row body as an <see cref="ObjectNumberingRow"/> (table 105, size 12).</summary>
    public ObjectNumberingRow AsObjectNumbering() => ObjectNumberingRow.Decode(this);

    /// <summary>Decodes a generated reinforcement member identity (table 131, size 20).</summary>
    public GeneratedReinforcementMemberIdentityRow AsGeneratedReinforcementMemberIdentity() =>
        GeneratedReinforcementMemberIdentityRow.Decode(Body.Span);

    /// <summary>Decodes the row body as a <see cref="BoltRow"/> (table 107, size 24).</summary>
    public BoltRow AsBolt() => BoltRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="BoltAttrRow"/> (table 108, size 316).</summary>
    public BoltAttrRow AsBoltAttr() => BoltAttrRow.Decode(this);

    /// <summary>Decodes the row body as an <see cref="ObjectModificationRow"/> (table 132, size 20).</summary>
    public ObjectModificationRow AsObjectModification() => ObjectModificationRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="PositioningRow"/> (table 119, size 52).</summary>
    public PositioningRow AsPositioning() => PositioningRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="ModelPlaneRow"/> (table 138, size 276).</summary>
    public ModelPlaneRow AsModelPlane() => ModelPlaneRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="GridPlaneLabelRow"/> (table 139, size 100).</summary>
    public GridPlaneLabelRow AsGridPlaneLabel() => GridPlaneLabelRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="BoltHoleRow"/> (table 140, size 48).</summary>
    public BoltHoleRow AsBoltHole() => BoltHoleRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="BoltHoleSnapshotRow"/> (table 10000212, size 32).</summary>
    public BoltHoleSnapshotRow AsBoltHoleSnapshot() => BoltHoleSnapshotRow.Decode(this);

    /// <summary>Decodes the row body as an <see cref="ObjectPhaseRow"/> (table 141, size 8).</summary>
    public ObjectPhaseRow AsObjectPhase() => ObjectPhaseRow.Decode(this);

    /// <summary>Decodes the row body as a <see cref="BoltHolePointsRow"/> (table 142, size 60).</summary>
    public BoltHolePointsRow AsBoltHolePoints() => BoltHolePointsRow.Decode(this);
}
