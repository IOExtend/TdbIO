---
title: Public API
---

# Public API

The `TdbIO` package is the supported surface listed here. Every public type is in the namespace `TdbIO`. Everything else
(the readers, the gzip and CRC-32 code, the kind detection) is `internal` in `TdbIO.Internal`; it can change in any
release and is visible only to the test project through `InternalsVisibleTo`.

Constructors of documents and of the types they hold are internal: documents are made only by `TdbFile.Open`. Every
document is read-only, holds its data in memory, keeps no stream open (nothing is `IDisposable`) and is safe to read
from several threads.

## Opening a file

| Type | Use |
| --- | --- |
| `TdbFile` | `DetectKind(path)` and `DetectKind(stream, fileName)` inspect at most the first 64 KiB. They give `Unknown` for an incomplete or unrecognised signature. `Open(path, options)` and `Open(stream, fileName, options)` read the file into the document of its kind. The stream need not be seekable and is not disposed. The file name is used for reports, property presets and older reference cache tables. |
| `TdbFileKind` | `Unknown` or one of the file kinds listed below. |
| `TdbReadOptions` | `MaxUnpackedLength`: the most bytes read into memory, the unpacked size of gzip data or the size of an uncompressed file (default 1 GiB, valid range 1 to `Array.MaxLength`). `TextEncoding`: the encoding of templates and reports and of the text values in table rows, or null to choose it from the bytes. `Default` gives a new instance with the defaults. |
| `TdbDocument` | The base class of every document: `Kind` and `Warnings`. |

The kind of each document:

| Kind | Document | Detected by |
| --- | --- | --- |
| `Db1` | `Db1Document` | gzip data that unpacks to `Xsteel` with type byte 0x85 |
| `Db2` | `Db2Document` | gzip data that unpacks to `Xsteel` with type byte 0x80 |
| `Drawing` | `DrawingDocument` | gzip data that unpacks to `Xsteel` with type byte 0x20 (`.dg` version 9.52) |
| `DrawingDatabase` | `DrawingDatabaseDocument` | gzip data that unpacks to `Xsteel` with type byte 0x23 (`.dg` version 9.52) |
| `DrawingLayout` | `DrawingLayoutDocument` | raw `Xsteel` type 0x20 with the layout identifier list and first section header (`.lay` versions 7.98 and 9.52) |
| `DrawingSnapshot` | `DrawingSnapshotDocument` | raw `DPM` header (`.dg.dpm`) |
| `IdRanges` | `IdRangeDocument` | gzip data that unpacks to `IdRangeMapper` |
| `GuidMapper` | `GuidMapperDocument` | gzip data that unpacks to `!Guid mapping for ` |
| `TrimBim` | `TrimBimDocument` | an uncompressed file with the `TRB8` identifier at byte 4 |
| `LegacyReferenceLayers` | `LegacyReferenceLayersDocument` | a gzip cache layer table named `layers.tsfodat` |
| `LegacyReferenceMaterials` | `LegacyReferenceMaterialsDocument` | a gzip cache material table named `materials.tsfodat` |
| `LegacyReferenceInstances` | `LegacyReferenceInstancesDocument` | a gzip cache instance table named `instances.tsfodat` |
| `LegacyReferenceDefinitions` | `LegacyReferenceDefinitionsDocument` | a gzip geometry definition table named `definitions.tsfodat` |
| `LegacyReferenceTextures` | `LegacyReferenceTexturesDocument` | a gzip image table named `textures.tsfodat` |
| `LegacyReferenceInfo` | `LegacyReferenceInfoDocument` | a gzip import diagnostics table named `info.tsfodat` |
| `LegacyReferenceSolids` | `LegacyReferenceSolidsDocument` | a gzip table of polygonal records named `solids.tsfodat` |
| `Dbv` | `DbvDocument` | gzip data that unpacks to `DBV@` (uncompressed `DBV@` data is `Unknown`) |
| `History` | `HistoryDocument` | an uncompressed SQLite 3 header |
| `MaterialCatalog` | `MaterialCatalogDocument` | a gzip-compressed version 3 material catalog (`matdb.bin`) |
| `BoltCatalog` | `BoltCatalogDocument` | an uncompressed version 3 bolt element catalog (`screwdb.db`) |
| `BoltAssemblyCatalog` | `BoltAssemblyCatalogDocument` | an uncompressed version 3 bolt assembly catalog (`assdb.db`) |
| `Nc1` | `Nc1Document` | uncompressed text starting with `ST`, optionally preceded by `**` comment lines in the 64 KiB detection prefix |
| `Template` | `TemplateDocument` | uncompressed text whose first word is `template`, after an optional UTF-8 byte order mark and blank lines |
| `Report` | `ReportDocument` | no signature: content that is not recognised, in a file whose name ends with `.xsr` |
| `ObjectGroup` | `ObjectGroupDocument` | uncompressed text starting with `TITLE_OBJECT_GROUP`, after an optional UTF-8 byte order mark and blank lines |
| `ObjectRepresentation` | `ObjectRepresentationDocument` | uncompressed text starting with `REPRESENTATIONS`, after an optional UTF-8 byte order mark and blank lines |
| `RectangularGridPreset` | `RectangularGridPresetDocument` | a `.grd` file with rectangular grid property fields |
| `RadialGridPreset` | `RadialGridPresetDocument` | a `.rgrd` file with grid property fields |
| `GridLinePreset` | `GridLinePresetDocument` | a `.grdp` file with grid line property fields |
| `ModelViewPreset` | `ModelViewPresetDocument` | a `.mvi` file with model view property fields |

An `Xsteel` file with any other type byte is `Unknown` for `DetectKind`; `Open` throws `InvalidDataException` naming the
type byte. Gzip data is never a report, whatever its file name.

## Exceptions

| Exception | When |
| --- | --- |
| `InvalidDataException` | Malformed, cut or inconsistent data; an unknown `Xsteel` type; a limit exceeded; a file that is not recognised; text that a forced `TdbReadOptions.TextEncoding` cannot decode. No partial result is returned. The message ends with ` at offset 0x…` (and ` line N` for line-based text), and `Exception.Data["Offset"]` holds the offset as a `long`: in the unpacked data for the content of gzip files, in the file for errors of the gzip wrapper itself (header, compressed data, size and CRC-32) and for other files; the error for input longer than a read limit gives that limit. Syntax errors in templates, object groups and representations use character offsets. |
| `NotSupportedException` | A drawing version other than 9.52, or a report with a UTF-16 byte order mark, an object group version other than 1.04 or 1.05, or an object representation version other than 1.03 or 1.04. A template in UTF-16 does not start with the word `template` as bytes, so it is not recognised and gives `InvalidDataException`. |
| `ArgumentNullException`, `ArgumentException` | A null or empty path, a null or unreadable stream, a null key for `TemplateBlock.GetValue`. |
| `ArgumentOutOfRangeException` | `TdbReadOptions.MaxUnpackedLength` out of range. |
| `IOException`, `UnauthorizedAccessException` | The file or stream cannot be read. |
| `InvalidOperationException` | `TextChain.RevealSaveText` on a chain that is not a save stamp. |

## Warnings

`TdbDocument.Warnings` lists values that were kept although they differ from what is expected, one line each with an
offset or line number. A warning never contains text from the file. Warnings are given for:

- a model database whose header before the id map is not of the known variant (the id map is then not read and
  `IdMap` is null), and an id map field at offset 65 other than 0x0D or 0x10D (the field at offset 73 is kept raw and
  never checked, because no value of it is known to be expected);
- id ranges that do not follow each other, or a next free value that is not the end of the last range;
- a `history.db` whose length is not page size times page count;
- DBV@ numbers that differ from the values always seen, and table sections of DBV@ files with a row marker other than `0x01` or `0x04`
  or descriptors other than 0 and 1 (the second prologue number, `Prologue[1]`, is kept raw and never checked, because
  it is known to vary);
- a DSTV NC contour (`AK`) whose last point is not its first point.

## Model databases

| Type | Use |
| --- | --- |
| `Db1Document` | A model database (`.db1`, `xslib.db1` and their `.bak` copies). `Version` (`d.dd`), `ModelGuid`, `IdMap` (entries in file order, or null), `IdMapField65` and `IdMapField73` (raw numbers, null when the id map is not read), `Payload` (the whole unpacked file; offsets refer to it). `ReadTextSections()` and `ReadTables()` read on request and build new lists on each call. `ReadDrawings()` reads the drawing table (table 27) on request, without its deleted and superseded rows. `ReadModel()` decodes a connected, read-only object model graph (<see cref="TeklaModel"/>) of parts, assemblies, bolts, welds and attributes. |
| `IdMapEntry` | `Sequence`, `Id` (GUID) and `Value` (raw, meaning not known). |
| `TextSection` | A section of 54-byte text rows: `Offset`, `RowCount`, `Chains` (in the file order of their heads) and `OrphanRowIds` (rows that belong to no chain, reported instead of dropped). The links of all rows are checked, orphans included: a link to a missing id, a cycle or two rows linking to one row is an error. |
| `TextChain` | One text: `HeadId`, `HeadTag` and `HeadField13` (raw), `RowIds` (chain order), `Text` (the bytes as stored, not decoded). `IsSaveStamp` is true when the text starts with `Save:`; `SavedAt` is its date and time, or null. `RevealSaveText()` returns the revealed bytes of a save stamp: fields separated by `;`. Fields after the date and time can hold names of people or machines; do not log them. |
| `PoolSaveStamp` | `Db1Document.ReadPoolSaveStamps()` reads save stamps from active table-50 string chains in head-row order. The result contains `HeadId`, `HeadOffset` in the unpacked file, and `SavedAt` as the stored local date and time or null. |
| `Db2Document` | A model records file (`.db2`, `xslib.db2` and their `.bak` copies): `Version`, `ModelGuid`, `Records` (in file order, ending exactly at the end of the file) and `Payload`. |
| `Db2Record` | `Offset`, `Key`, `Count`, `RowSize` and `Rows`: `Count` times one marker byte and `RowSize` bytes, raw. |

`Db1Document.ReadTransactionIndex()` reads the TimeId counter preceding the model tables.
The `Db1TransactionIndex` exposes `FirstTimeId`, `EndTimeIdExclusive`, the signed counter `Steps` and
`TrailingSequences`. Each `Db1TransactionStep` contains its starting and next TimeId and the sequence
number of the associated entry in `IdMap` (zero for an unassociated step). Steps can advance, stay in
place or move backward. Positive steps can cover overlapping ranges. Keep steps in file order when
reconstructing the counter. The method returns null for a file without a readable id map or table area.

`FindIdMapEntry(sequence)` resolves the sequence on a step or range to the stored GUID and raw value.
`TrailingEntries` resolves `TrailingSequences` in file order, including repeats. If the final step
references an entry whose raw value equals `FirstTimeId`, `FirstTimeIdEntry` exposes that entry.
`FinalAllocationTimeIdCount` returns the stored size of the final allocation before the file rounds it
up to a multiple of 32. It requires the recognized final three ranges and their matching id-map
entries, and returns null for other layouts. `Allocations` contains this final range and earlier surviving ranges when the three consecutive id-map
records also have the recognized GUID sequence. An allocation count measures the interval before
rounding. The set of TimeIds in table rows can be much sparser. The meaning of the remaining raw
id-map values is undetermined.

`Ranges` contains the surviving half-open intervals after replaying the steps. Advances allocate
intervals and backward steps trim them. The lowest surviving TimeId can precede `FirstTimeId`, the
counter value before the first step. Use `FindRange(timeId)` with a row's `CreationTimeId` or
`DeletionTimeId`. The method returns null outside the surviving ranges. A range can exist with
`IdMapSequence` equal to zero when it has no associated entry in `IdMap`.

`Db1Document.ReadModelViews()` reads the active saved view records in table 251, including rows
with no name. The supported 1376- and 1416-byte layouts expose the local view ID, name, depths,
the three basis axes and origins of the view and display coordinate systems, work area corners,
projection, display orientation and the names of the object group filter and representation.
Depths, origins and work area coordinates are in millimetres.

`TdbFile.Open()` also reads a saved model view property preset (`.mvi`) as a
`ModelViewPresetDocument`. Pass a `.mvi` file name when opening a stream. The preset
contains the saved view name, object filter and representation, projection, view depths
and three plane points. Depths and points are in millimetres. The reader exposes the
saved enable switches for representation, projection, depths and plane points separately
from their values. A missing projection has value `Unknown` and other missing decoded
values are null. The grid, grid plane, pour-break and reinforcement visibility switches
describe the preset. `Settings` retains the stored field tokens, with the common prefix
removed in prefixed files.

`ModelViewRow.GetDepthRange()` returns the signed depth limits along a unit
normal of the saved view plane. The limits are dot products with the normal
in model millimetres and support inclined views. `GetAxisAlignedWorkArea()`
intersects the saved work area with axis-aligned depth boundaries. An
inclined depth range keeps its original work area when requested as a box.
`GetActiveDisplayAxes()` selects the stored view or 3D display directions
according to the saved orientation.

`ModelViewRow.Visibility` exposes the saved object-type switches as two flag sets. `ModelObjects`
contains the general view settings. `InsideComponents` contains the decoded switches for
points, parts, components, bolts, cuts, welds, fittings, bolt holes, construction planes and
reinforcement within components. These settings are independent of the named object filter
and representation. The saved pour view mode remains unresolved. In a controlled Tekla Structures 2026 model,
the `PoursVisible` API setting returned to false after saving with pour management enabled, while
the separate pour-break setting persisted.

`ModelViewVisibility.IsVisible(types, model, objectId)` evaluates the saved
type switches using the model's resolved component ownership. Display types
with separate component switches use those switches inside a component.
Outside a resolved component, either switch enables the type. Types with
only a general switch use it throughout the view. All requested types
must be enabled. Consumers select the display type to check, such as
`Bolts` for fasteners or `BoltHoles` for their openings.

`Db1Document.ReadNumberingReferences()` returns the saved table 105 rows in file order,
including superseded associations. Each result exposes the original `TableRow` (marker,
offset and both TimeIds), the decoded association, and the referenced active entry if its
positive identifier resolves to a unique table 94, 95 or 96 row. Use
`TeklaModel.GetNumberingReferences(objectId)` to select the rows for a stored identifier,
including for a generated member. The association's `Field4` remains the original value.
`SourceTableKey`, `SourceRow` and `SourceGuid` identify the source when exactly one row
with the same identifier and marker exists in table 1 or 131. Table 131 stores generated
reinforcing member identities and can be decoded with `AsGeneratedReinforcementMemberIdentity()`.

`Db1Document.ReadModificationEvents()` returns table 132 events with their markers and
transaction bounds. `TeklaModel.GetModificationEvents(objectId)` selects the rows for
a saved object identifier. The event can resolve an object row with the same marker.
Codes 5 and 52 reference another table 132 event when the dependency ID resolves uniquely.
For code 53, a table 38 or 39 row must match the dependency ID, object ID, marker,
and a TimeId one less than the saved time reference. For code 54, `GroupedDependencyRows`
contains the 32-byte rows from table 10000212 with the same dependency ID at offset 0,
object ID at offset 8 and row marker. The rows retain file order. A grouped match sets
`DependencyTableKey` and leaves `DependencyRow` empty. Unresolved dependencies keep the
stored reference in `Modification.DependencyId`.

`Db1Document.ReadBoltHoleSnapshots()` decodes saved table 10000212 rows with
their marker and both TimeIds. The snapshot contains the bolt group ID, the
ordinal within the group, the part ID and the saved axial point and signed
length in millimetres. `TeklaModel.GetBoltHoleSnapshots(boltId)` selects the
rows for that stored ID in file order, including when the bolt group no longer
has an active record. `TableRow.AsBoltHoleSnapshot()` also decodes the rows
returned by `GroupedDependencyRows`. The snapshots can predate the current
hole records that `ModelBolt.Holes` exposes from table 140.

`TimeReference` resolves `Modification.ModTime - 1` independently of the stored dependency ID.
Code 1 can match either TimeId of an attribute. Codes 2, 3 and 5 match the trailing
TimeId of a phase, object or coordinate-system row, respectively. Codes 50 and 98
match the trailing TimeId of supported model tables. Initialization codes 103, 104,
105 and 107 match attribute creation. Each match requires a unique row for the
saved identifier, marker and applicable TimeId. An active code 98 event can also match an
updated reference-model row in table 55. The owner must be a reference model and the
dependency ID must be zero. The table 55 trailing TimeId must be later than its creation
TimeId, and the event's trailing TimeId must be one greater than its saved time.
`Db1ModificationEvent.ReadUpdatedReferenceModel()` decodes a matched table 55
row on demand. It gives the stored scale, source path, revision list ID, current
revision hash and base point GUID from that row. The result describes the
saved row's state. The method returns null for events with other or unresolved
time references, including placement events that resolve to table 3.
For codes 52 and 53, the resolved
dependency is also the time reference when one of its TimeIds matches. A code 52
event for a weld can also resolve the trailing TimeId of a table 20 row with an
earlier creation TimeId. This requires the stored time to be two less than the
event's creation TimeId and a separate, earlier dependency event for a different
object with the same marker.

An active code 98 event on a reference-model insertion can also resolve a time
reference to a child that belongs to that insertion through a unique active type 48
relation. The event has zero dependency, its trailing TimeId is one greater
than the stored time, and its creation TimeId precedes the referenced time.
The stored time minus one matches both TimeIds of an active table 75 identity or
the creation TimeId of an active code 98 event on the child. The child event has
zero dependency and a trailing TimeId one greater than its own stored time.
A match requires a unique candidate.

For an active code 98 reference-model event with zero dependency, the event's trailing
TimeId must be one greater than its saved time. `TimeReference` must identify a table 3
placement whose trailing TimeId is later than its creation TimeId. When that row points to
a unique active table 47 record with both TimeIds exactly one less than the placement's
trailing TimeId, `UpdatedReferenceModelAxesRow` exposes the axes written with the update.
Use `AsCoordsysAxes()` to read the stored directions. Position-only updates that reuse
earlier axes expose the placement through `TimeReference`.

For a code 98 event, `PhaseDefinitionTimeReference` can identify a phase
definition from an unkeyed section. This requires no keyed time reference,
no stored dependency ID, and exactly one definition with the saved ID and
marker whose trailing TimeId matches `Modification.ModTime - 1` and is later
than its creation time. The saved time must be two less than the event's
creation TimeId.

`UpdatedPhaseDefinitionRow` can identify the phase definition written during
an active code 98 event with no stored dependency ID. The event ends one step
after the saved time. The phase write precedes it, with a gap determined by
whether a `COMMENT` association was removed, added or reused. The property
records the affected phase and leaves the reason for the update unspecified.

For code 4, `UpdatedPourAssignmentRow` resolves a type 99 relation from table 16.
The event's stored time must be two less than its creation TimeId. The relation
must match the event's object ID and marker, and its trailing TimeId must be one
more than the event's creation TimeId and later than the relation's own creation.
`TimeReference` can also identify the earlier unassigned relation of a different
object when that row is confirmed by another code 4 event and its trailing TimeId
matches `Modification.ModTime - 1` uniquely.

For code 54, `TimeReference` can identify an earlier table 132 event in addition
to any `GroupedDependencyRows`. Its creation TimeId must match the saved time
minus one and be three before the current event's creation. A code 52 target
must point by ID and creation TimeId to another code 54 event that stores the
same dependency ID. A code 98 target must refer to the current object's saved
assembly, and the current dependency ID must equal the current object's ID.

`Db2Document.ReadNumberingSeries()` reads the labels of active key-22 rows with an 80-byte body.
Each `Db2NumberingSeries` exposes the stored label, the prefix and signed start number, and the raw
words at offsets 52, 56, and 72. Its offset points to the marker in the unpacked file.
`PartPosition`, `AssemblyPosition` and `ReinforcementPosition` name those three stored positions.
The positions come from the saved series and can differ from the highest positions in the current DB1.

## Drawing files

`DrawingDocument` exposes `Version`, `HeaderEntryCount` and the raw identifiers in file order through
`GetHeaderEntryId(index)`. The last entry has a zero flag and is included in the count. `ContentOffset` locates the
first byte after the list. `Content` contains the bytes from that offset to the end, and `Payload` contains the
whole unpacked file.

`ReadSections()` enumerates the drawing sections in file order, including those with no rows. Each
`DrawingSection` exposes `Offset` (the start of its header), `Count`, `RowSize` (the row body size) and
`Rows`. The raw rows refer to the unpacked file buffer. Each starts with its flag byte followed by
`RowSize` body bytes. Malformed content gives an `InvalidDataException` during enumeration.

`ReadTextSection()` reads the drawing's 46-byte text rows and follows their links by ID to assemble
`TextChain` values, including embedded XML. `TextSection.Offset` refers to the section header.
The chains expose their source bytes and IDs in chain order. `IsSaveStamp` is false for drawing chains.

`ReadViews()` returns the stored view record offset, identifier and view number.
`ReadViewLabelLinks()` returns nonzero links from view fields 2793, 2797, 2801 and 2805 to label XML.
Match `TextHeadId` to `TextChain.HeadId` from `ReadTextSection()`. Different views may share a text chain.
`ReadViewGeometry()` returns each view with its two stored coordinate systems and `StoredScale`.
Each system consists of an origin and two points on its axes, as doubles. An all-zero system is null.
`FirstPlanarBounds` and `SecondPlanarBounds` give the stored X/Y ranges associated with those systems.
Each all-zero range is null. Bounds with equal edges are preserved.
`StoredScale` is the positive value from the file. The reader preserves its representation.
`ModelObjectGuid` contains the optional GUID stored in the view record. Resolve it with
`TeklaModel.FindObject(Guid)` on the corresponding model. `PaperOrigin` gives the stored paper
origin at `Field353`. `ToPaperPoint(point)` converts displayed view coordinates to paper millimetres
using the stored origin and scale. `Field1337` preserves the second position pair by its byte offset.
`ReadViewShorteningIntervals()` returns the stored X-axis cut intervals in section 8.
Match `ViewNumber` to `DrawingView.Number`. `StartX` and `EndX` delimit each cut in the original
view coordinates. `StoredShorteningGap` on `DrawingViewGeometry` gives the gap left by each cut
in paper millimetres.
`ReadViewPlacementLinks()` returns the stored placement links in section 45. Match the source
`ViewNumber` and any non-null `RelatedViewNumber` to `DrawingView.Number`. `Direction` gives the
paper axis and sign from the source view to the related view. Unspecified and unrecognized
directions leave `RelatedViewNumber` null. The original related-view field, code and trailing bytes
remain available.

`ReadModelObjectReferences()` reads drawing records of type 259 in file order. Each reference has a
drawing record ID, a view number and a stored model object GUID. Match the view number within the
same drawing and use `TeklaModel.FindObject(Guid)` on the corresponding model to resolve the object.
The stored GUID remains available when the current model has no matching object.

`ReadViewObjectLinks()` reads links in section 43. Match `ViewNumber` to `DrawingView.Number`.
The model object and assembly fields both store GUIDs and can be resolved against the model.
`ReadViewObjectDetails()` reads section 44. Match `ViewObjectLinkId` to the section 43 link's `Id`.
The detail can reference a different model object from its linked record. When
`SupplementalValueFlag` is one, `GetSupplementalValue(slot)` returns the original double for
each slot selected by `SupplementalValueMask`. Both readers preserve the original row bodies.

`ReadObjectIndex()` returns the stored object IDs, type codes, view numbers and related object IDs in file
order. The index may include objects with no separate record. Join a nonzero `RelatedObjectId` to `Id` in
the same index. Some view numbers have no matching `DrawingView`.
`DrawingModelObjectLabelLink.DrawingObjectId` and object-scoped `DrawingPropertyLink.ScopeId` values can
be matched to `Id` in this index within the same drawing.
The model object label link can also refer to an `Id` from `ReadViewObjectLinks()`.

`ReadPluginReferences()` returns plug-in object IDs, stored view numbers and `NameTextHeadId` links.
Match a name link to `TextChain.HeadId` from `ReadTextSection()` in the same drawing. The plug-in object
ID also matches the type-305 entry in `ReadObjectIndex()` and the scope of its stored properties.
`ReadPluginObjectLinks()` reads associations with code 100006. Match `PluginId` to a plug-in ID
from `ReadPluginReferences()` and `DrawingObjectId` to an entry from `ReadObjectIndex()`. A matching
`DrawingModelObjectReference.Id` gives the referenced model object's GUID when present.

`ReadModelObjectAssociations()` returns drawing object IDs and model GUIDs from associations
with codes 264, 100010 and 100011. Match `DrawingObjectId` to the index within the same drawing.
Code 264 associates a mark with a model object. If the model object is absent from the current model,
the stored GUID is still returned.

`ReadDimensions()` returns type-256 dimensions with their two endpoints, stored direction,
view number and dimension set ID. Match `DimensionSetId` to `DrawingDimensionSet.Id` from
`ReadDimensionSets()`. Any nonzero `MarkTextHeadId` or `DimensionMarkTextHeadId` identifies an XML
text chain from `ReadTextSection()`. `ReadDimensionModelObjectLinks()` returns the stored associations
with a dimension ID, a dimension set ID and a model object GUID.
`ReadDimensionObjectReferences()` returns references in sections 29 and 30, including their dimension IDs,
stored codes, model GUIDs and original trailing bytes.
`ReadDimensionSetObjectReferences()` reads section 35, with the stored dimension set IDs, model GUIDs
and trailing bytes. It preserves set IDs missing from `ReadDimensionSets()` and empty model GUIDs.
The dimension also exposes the stored set reference point and its signed `PaperLineOffset`.
`GetLinePoint(view)` uses the matching `DrawingViewGeometry` from the same drawing. It displaces
the start point along the stored direction by `PaperLineOffset * StoredScale` for scales at least one,
or `PaperLineOffset / StoredScale` for scales below one. The result uses the stored view coordinates.

`ReadSectionMarks()` returns type-273 straight section marks with both stored XYZ points.
Match `ViewNumber` to `DrawingView.Number` from `ReadViews()` for the view that contains the mark.
Match `SectionViewNumber` to the same field for the view created by the cut. It is null when no
reference is stored.
`ReadSectionViewLinks()` reads the section 34 link table. Match each `SectionMarkId` to
`DrawingSectionMark.Id` and each `SectionViewNumber` to `DrawingView.Number`. A mark can carry its
own section view number even when the link table has no row for it.
`TextHeadId401`, `TextHeadId405`, `TextHeadId609` and `TextHeadId613` are the four stored links
to mark XML in `ReadTextSection()`. A zero ID means the link is absent. `Field13` preserves the raw value.

`ReadDetailMarks()` returns type-303 circular detail marks. Match `ViewNumber` to the
containing view and `DetailViewNumber` to the associated detail view. `Center` and `Radius` come
from the two stored ends of the diameter in view-local paper millimetres. `LabelPoint` gives
the start of the label line. The mark, detail name and scale each have a stored text chain link.

`ReadTextAnnotations()` returns type-254 annotations with their view numbers and text frame
centers in view coordinates. If present, `TextHeadId521` and `TextHeadId585` resolve to text
chains in the same drawing. Some annotations have visible text while both stored links are zero.
`ReadAnnotationPlaneLinks()` returns the two stored model GUID and plane-name pairs for each
link. Match `AnnotationId` to `DrawingTextAnnotation.Id` and each nonzero `TextHeadId` to a
text chain. The three remaining numeric fields are preserved as stored.

`ReadType278Objects()` returns the object ID, containing view number and stored coordinate system of each
type-278 record. `Field89` and `Field97` preserve the two following doubles.
`ReadGeometryGroupLinks()` returns the type-279 associations. Match `DrawingObjectId` to the type-278
object's ID and `GroupId` to the ID from `ReadGeometryGroups()`. Each group reports its raw `Field5`.
`ReadGeometryPointRecords()` returns the geometry records of section 15 in file order. Types 1, 3 and 4
have one, three and four XYZ points respectively. Unrecognized types retain their IDs and links, with
their original bytes available through `ReadSections()`.
Pass a type-278 object's `GeometryHeadId` to `ReadGeometryChain()` to follow the stored records in order.
The method returns an empty list when the head ID is zero and reports missing, repeated or cyclic IDs.
For a point in the object's local XY plane, use `object.CoordinateSystem.TransformPlanePoint(point)`
to get its coordinates in the containing view. The view's `ToPaperPoint()` applies paper scale and translation.

`ReadGrids()` and `ReadGridLines()` return the stored grids and grid lines. Join
`DrawingGridLine.GridId` to `DrawingGrid.Id` in the same drawing. Resolve each
`ModelObjectGuid` using `TeklaModel.FindObject(Guid)` on the corresponding model.
Nonzero text head IDs refer to chains in `ReadTextSection()`. The chains may be empty.
`DrawingGridLine.LineTypeCode` and `ColorCode` give the stored appearance codes.
`DrawingGridLine.Field209` and `Field225` preserve the two stored XYZ values by offset.
For the model grid plane's label, match the resolved model object's `Id` to the `Id` from
`Db1Document.ReadGridPlaneLabels()`. That method returns the active rows of table 139.
`TableSection.AsGridPlaneLabels()` decodes all rows of that table.

`Db1Document.ReadGridDefinitions()` reads active rectangular grid definitions from table 14.
It preserves the three coordinate expressions and three label strings. `GridDefinitionRow.GetAxisPositions(axis)`
expands repetitions, accumulates X and Y spacings and preserves Z elevations. It pairs each position with its
stored label when available. Positions are local to the definition. Actual model plane coordinates can differ
from these values. Match the model grid's object ID to `GridDefinitionRow.Id`.
`GridDefinitionRow.Extensions` gives the six default extensions along the grid axes in millimetres.

`Db1Document.ReadRectangularGridGeometry()` returns each definition with its saved placement
and member planes. It resolves the grid ID through table 3 and that row's `AttrId` through table 47.
The origin and directions are optional when their records are missing or ambiguous. Individual
member planes preserve their own placement and extensions.

`Db1Document.ReadGridPlaneGeometry()` resolves the actual saved geometry of the grid planes in table 139.
It joins the plane ID to table 3 and the coordinate system's `AttrId` to table 47. The result includes the
origin and both stored direction vectors of each plane. Resolve the GUID of a `DrawingGridLine` through
`TeklaModel.FindObject(Guid)` and match the object's `Id` to `GridPlaneGeometry.Id`.
`GridPlaneGeometry.GridId` identifies the parent grid through an active type-7 relation in table 16.
It is null when the active links and grid objects do not resolve to a unique parent.
`GridPlaneGeometry.IntersectView(frame, bounds)` returns the geometric intersection clipped to the supplied
view bounds. Pass a coordinate system and matching bounds from `ReadViewGeometry()`.
`GridPlaneGeometry.SecondLength` gives the optional span along the second stored direction from
table 138. `CoordinateSystem.Length` gives the first span. With both spans available,
`IntersectFiniteView(frame, bounds)` also clips the result to the saved grid plane rectangle.
`GetBoundary()` returns the four saved plane corners in model millimetres, in perimeter order.
The saved origin and spans already include the plane extensions.
`GridPlaneGeometry.Extensions` gives the four stored grid-plane extensions. For a vertical plane,
`GetPlanAxis()` gives the horizontal segment at the unextended base elevation, including the
left and right extensions.

Open a rectangular grid preset (`.grd`) with `TdbFile.Open()` to get a
`RectangularGridPresetDocument`. It exposes the coordinate expressions, labels, origin,
extensions and saved magnetism settings. `GetAxisPositions()` uses the same expansion
rules as the DB1 grid definition. `Settings` retains the stored value tokens, including
style values and switches. A preset describes the values available to apply in Tekla.
When opening a stream, pass a `.grd` file name so the reader can distinguish a rectangular
preset from a radial one with the same structure.

`RadialGridPresetDocument` reads radius, angle and elevation expressions and their labels
from `.rgrd`. `GetRadii()` and `GetAngles()` sum relative increments. Angles use degrees.
`GetElevations()` uses the absolute elevations relative to the grid origin.
`GridLinePresetDocument` reads `.grdp` and exposes the label, depth, left/below and right/above
extension pairs in file order, magnetism, and drawing visibility. The enable switches for
magnetism and drawing visibility are available separately. Pass the corresponding file name
when opening either format from a stream.

`Db1Document.ReadModelPlanes()` reads the active plane records in table 138, including planes
without a row in table 139. Each `ModelPlaneRow` has the object ID, the stored name and the second
span. The stored name may be empty. Grid labels come from table 139. Join the plane's ID to table 3
for the origin and first span, then follow `AttrId` to table 47 for the two directions.
`TableSection.AsModelPlanes()` decodes every row of the section.

`ReadModelObjectLabelLinks()` returns drawing rows with their stored drawing object ID and up to three
model object GUID and label text pairs. Match each `TextHeadId` to a `TextChain.HeadId` from `ReadTextSection()`
on the same drawing. Use `TeklaModel.FindObject(Guid)` on the corresponding model for each `ModelObjectGuid`.
`Third` is null when both of its stored fields are zero. `Field9` is a raw value from the row.

`ReadMarkTextLinks()` returns the five stored text links per type-264 row, in row and field order.
Join each `ViewNumber` to a `DrawingView.Number` and each `TextHeadId` to a `TextChain.HeadId`
within the same drawing. `FieldOffset` gives the link's position relative to the row flag.

`ReadMarkPositionLinks()` returns links from marks to type-311 objects. Join `MarkId` to
`DrawingMarkTextLink.ObjectId` and `PositionId` to `DrawingMarkPosition.Id` from `ReadMarkPositions()`
within the same drawing. A mark can have several positions. `ReadMarkPositions()` preserves both stored
X/Y pairs, including zero values, and the raw `Field61`. Use `ReadObjectIndex()` for the stored view number.

`ReadPlaneLabelReferences()` returns the owner ID, the plane label's text head ID and two stored pairs
from section 36. Match `TextHeadId` to `TextChain.HeadId` from `ReadTextSection()`. The original label
bytes can contain a plane name, `dr_plane_name_none` or an empty value. Some owner IDs have no entry
in `ReadObjectIndex()`. The unit and role of the two pairs are still unknown.

`ReadNumericProperties()` returns records with `Offset`, `Id`, `TypeCode`, `Name` and a double-precision `Value`.
The type codes 0 and 1 are given as stored. `ReadTextProperties()` returns `Offset`, `Id`, `Name` and a text
`Value`. Names are decoded as strict ASCII. Text values use the encoding in `TdbReadOptions.TextEncoding` when
provided or strict ASCII by default. Offsets of both records point to their row flag. Each method checks the
sections through the requested property section.

`ReadNextObjectId()` reads the drawing object counter from `gr_next_object_id`. It returns an unsigned
integer when present, or `null` when the property is absent. Property and property-link IDs can extend
beyond the counter.

`ReadNumericPropertyLinks()` and `ReadTextPropertyLinks()` return the stored link IDs, property IDs and scope
values in file order. Match `PropertyId` to the corresponding numeric or text property in the same drawing.
`ReadViewPropertyPresets()` resolves nonzero scopes of `gr_cl_view_prop` links to views. Each assignment exposes
the view, the stored link and the preset name as recorded, including whitespace.

`ReadSize()` returns a `DrawingSize` with `Width` and `Height` in millimetres in the stored orientation.
It checks the two copies of these dimensions in the drawing file. Invalid or conflicting values cause an
`InvalidDataException` with the unpacked byte offset.

## Drawing snapshots

`DrawingSnapshotDocument` exposes the saved `Size` in millimetres, `Title`, and `FirstViewId`.
`Field3` preserves the raw value at byte offset 3. `Content` contains the graphic data
after the 144-byte header. `Payload` includes the header. `TdbReadOptions.TextEncoding` can override decoding
of the title, graphic text and resource names. The `tdbio info` command reports the snapshot title,
dimensions, first view ID and content range.

`ReadLeadingViewHeaders()` reads consecutive view headers through the first one that declares graphic
objects. The supported layouts have marker 0x71, 0x74, 0x76 or 0x78 at byte 4. Each header exposes
its ID, paper origin, stored scale, stored object count and the offset after the header. The paper origin
has single precision in 0x71, 0x74 and 0x76 and double precision in 0x78. `CoordinateSystem` is
null for an all-zero frame. Other frames expose the three stored points at double precision.
The axis displacements keep their stored lengths, including Y axis displacements longer than one unit.
For layout 0x78, `StoredShorteningGap` gives the saved gap in paper millimetres. The corresponding
JSON field is `storedShorteningGap`. Earlier layouts return null and omit the JSON field.
`ToPaperPoint()` adds the paper origin to a view-relative graphic point. `ToModelPlanePoint()`
scales that same input by the stored view scale and maps it along the normalized axes of the model
view plane. It returns null for a view without a coordinate system.

`ReadLeadingViewObjects()` reads the first view with graphic objects. It follows counted
primitive runs and returns straight segments, circular arcs, circles and standalone points in view-relative
paper millimetres.
Each `Record` also preserves the object's style and other graphic commands as bytes.

`ReadGraphicViews()` enumerates the views in file order, including empty views. Both graphic readers support
layouts 0x71, 0x74, 0x76 and 0x78. Layouts 0x71, 0x74 and 0x76 store single-precision graphic coordinates.
Each `DrawingSnapshotGraphicView` returns its header and the physical graphic records of that view. A view's
`StoredObjectCount` can differ from the number of physical records. Objects can repeat an ID and empty
records are preserved. Straight segments and arcs, including those inside contours, appear in `Lines`
and `Arcs` in file order within each collection. A `DrawingArcSegment` exposes its endpoints, stored
`SagittaRatio`, and computed `SweepRadians`. Positive sweeps are counterclockwise in XY. `Circles` provides
each center and radius. `Points` provides the standalone XY positions. Each collection preserves file order.
Each element of `Texts` gives the stored position, rotation in radians, text height in paper millimetres,
text and font name. `StoredMetric` preserves the additional numeric field that follows height.
`Symbols` exposes each symbol's position, rotation, resource name, index, and raw numeric fields.
`Images` exposes each image's resource name, position, and size in paper millimetres. Its
`StoredMetric` is present when the image command carries the additional numeric field.
Each element of `ContourGroups` preserves the stored command tag, contour boundaries, and the order of
straight and circular segments. A tagged hatch contour exposes its `Hatch` with line families and dash lengths
in pattern coordinates, both stored color codes, and the raw pattern header.
`Hatch.Placement` exposes the stored scale coefficients, scale factor, origin and rotation. When the coefficients
are equal, `OriginInView` and `ToViewPoint()` give positions in view-relative paper millimetres.
For the mixed sequence of graphics, `InitialRun` gives the untagged count and style range. `Commands`
gives each following tag and byte range in file order. Use `Kind` to choose the typed collection and
`FirstIndex` and `ItemCount` to find its entries. An intervening style command has no typed entries,
and its `StoredRunCount` preserves the count from its header. A line batch is one command that refers
to a range of `Lines`. A contour command refers to one `ContourGroups` entry with its ordered segments.
The initial run, style commands, and line batches provide a `Style` with the stored color and line type
codes, any additional color code, and the exact style byte range.
If enumeration reaches a malformed record or an unsupported command, it reports the byte offset.
Previously yielded views and the raw
`Content` remain available.

`ToJson()` and `WriteJson()` export the snapshot header and graphics as native JSON. The stream overload
writes one view at a time and leaves the stream open. The writer overload writes a single object into the
caller-supplied `Utf8JsonWriter`. The payload includes physical object records as Base64, and the graphic
collections and commands use camel-case property names. Calculated coordinates such as `originInView`
may differ in their final digits across target frameworks.

## Drawing databases

`DrawingDatabaseDocument.Sections` lists the validated tables in file order.
Each section provides its offsets, row body width, stored descriptors and row count.
`GetRow(index)` returns the saved flag, the body bytes and the two trailer pairs
with their raw integers and GUIDs. Offsets refer to the unpacked `Payload`.
`ReadViews()` gives the saved view identifiers and numbers.
`ReadViewGeometry()` gives their stored coordinate systems, bounds, scale and paper positions.
`ReadViewShorteningIntervals()` and `ReadViewPlacementLinks()` give the saved view-relative
intervals and placement directions.
`ReadModelObjectReferences()` preserves the view numbers and model object GUIDs.
`ReadViewLabelLinks()` and `ReadMarkTextLinks()` link to the text head IDs in the same drawing.
`ReadSize()` reads and compares the two stored copies of the paper dimensions.
`ReadTextSection()` joins the stored text fragments, including embedded XML bytes.
`ReadNumericProperties()`, `ReadTextProperties()` and their link readers expose the saved
property values and scopes. `ReadNextObjectId()` returns the saved object counter when present.
`ReadViewPropertyPresets()` resolves the saved view preset assignments.
`ReadObjectIndex()` returns the stored type codes, object identifiers and view numbers in index order.
`ReadModelObjectAssociations()` keeps the saved drawing object IDs and model object GUIDs.
`ReadMarkPositionLinks()` gives the source and position IDs that join to `ReadMarkPositions()`.
`ReadModelObjectLabelLinks()` and `ReadPlaneLabelReferences()` return the saved text head IDs
and their associated GUIDs or plane coordinates.
`ReadDimensions()` and `ReadDimensionSets()` expose the stored endpoints, direction, paper
line offset and set/view IDs. The dimension reference readers preserve the saved model GUIDs,
table ordinals and trailing bytes.
`ReadSectionMarks()` exposes the source and target views, stored points and label links.
`ReadGrids()` and `ReadGridLines()` expose the saved grid and view IDs, model GUIDs, labels,
style codes and stored grid line coordinates.
`tdbio info` and `tdbio tables` summarize the tables.

## Drawing layouts

`DrawingLayoutDocument` exposes `Version`, `HeaderEntryCount`, `GetHeaderEntryId(index)`, `ContentOffset`,
`Content` and `Payload`. The last identifier carries no flag. The offset and byte ranges refer to the
uncompressed file. `ReadSections()` enumerates the raw `DrawingSection` values in file order.

`ReadSizes()` returns `DrawingLayoutSize` records with the row `Offset`, `Id`, raw `TypeCode`, `Name`,
nullable `StoredSize` in millimetres and the stored `TableSetId`. A zero pair gives a null `StoredSize`.
`ReadTableSets()` returns `DrawingLayoutTableSet` records with `Offset`, `Id`, raw `TypeCode` and `Name`.
Match a size's `TableSetId` to a table set's `Id` to find its primary table set.

`ReadTables()` returns `DrawingLayoutTable` records with `Offset`, `Id`, raw `TypeCode`, `Name`, `TableSetId`
and nullable `ReferencedTableId`. A zero reference gives null. The reader preserves table-set identifiers
even when the corresponding set is absent from the layout.
The same records expose the stored `Scale`, `XOffset` and `YOffset`, raw anchor point codes
`TableCornerCode` and `ReferenceCornerCode`, and the stored `Flags`.

In version 9.52, `ReadOptions()` exposes the record and option identifiers, the raw value type code, and the
stored text, integer and floating-point slots. `ValueType` names the known codes through
`DrawingLayoutOptionValueType`. Integer option 1 exposes the stored drawing-type bits through
`DrawingTypeMask`. That property is null for other records.

`ReadFrames()` exposes the stored frame numbers, raw type,
enabled and color codes, and distances from the left, top, right and bottom edges. Both methods return an empty
sequence in version 7.98.

The methods decode names and option text with `TdbReadOptions.TextEncoding` when given or strict ASCII otherwise.
Invalid rows give an `InvalidDataException` during enumeration.

## Table sections and DBV@ files

| Type | Use |
| --- | --- |
| `TableSection` | A section of fixed-size rows, from `Db1Document.ReadTables()` or `DbvDocument.Sections`. `Ordinal`, `Offset`, `End`, `Key` (schema table number in `.db1`, else null), `RowSize`, `Descriptors` (primary and secondary index specifications), `RowsOffset` and `Rows`. `Rows` is a view over the data: a row is built when it is read. Typed bulk decoders (`AsObjects()`, `AsParts()`, `AsPoints()`, etc.) decode all rows into typed record structs. |
| `TableRow` | `Offset` (of the marker byte), `Marker` (0x04 active, 0x0C deleted/superseded in `.db1`), `Body` (`RowSize` raw bytes), `A` / `CreationTimeId` (creation transaction TimeId) and `B` / `DeletionTimeId` (second transaction TimeId, which can record a later write on an active row or removal or replacement on a deleted row). `IsActive` and `IsDeleted` inspect the marker. `TextEncoding`: the encoding the typed decoders read the text values with, the `TdbReadOptions.TextEncoding` the file was opened with or null. Typed decoders (`AsObject()`, `AsPart()`, `AsPoint()`, etc.) decode the row body into typed record structs. |
| `DbvDocument` | A DBV@ file: `Name`, `DomainId` (`Prologue[1]`), `Generation` (`ListHeader[3]`), `BaseOffset`, `CurrentOffset` and `LastEventOffset` (the stored TimeId counters), `Prologue`, `ListHeader`, `GuidRecords`, `C9Records`, `Sections` and `Payload`. `ReadTransactionSteps()` decodes the steps of the TimeId counter on request. |
| `DbvGuidRecord` | `Value` (raw), `Index` (1-based, checked against the position) and `Id`. |
| `DbvC9Record` | A record that starts with `C9 C0 CE DB`: four raw numbers `R0` to `R3`. |

`DbvDocument.ReadOptions()` decodes the recognized Boolean, signed 32-bit integer,
double and string layouts in `EnvModelOptions` and `EnvDrawingOptions`. Each
`DbvOption<T>` gives the name and the two values in stored order, with the source
`TableRow` and its raw `Field0`. Text values use the file's text decoding option.
The DBV@ option and attribute readers accept row markers `0x01` and `0x04`.
Other domain and section layouts remain available through `Sections`.

`DbvDocument.ReadAttributeSchema()` reads object types, user-defined attribute
definitions, settings, object-type assignments and option list entries from recognized
`Environment` sections. Join by `DbvAttributeAssignment.ObjectTypeId` and
`AttributeId`, and use `DbvAttributeChoice.AttributeId` for a definition's choices.
Names are ASCII. Labels use the file's text decoding rule and preserve stored
translation keys. Empty labels are returned as empty strings. Each entry includes
the original `TableRow`. In 104-byte definition rows, `Field88` preserves the stored
signed word at that offset. For definitions with choices, `FindDefaultChoice(attributeId)`
matches that word to a unique choice's `ValueCode`. Negative codes are valid.
The lookup returns null when the matching choice is missing or ambiguous.
The method returns null in other domains and reports
unresolved object-type assignments and choice links with their source offsets.
Join `DbvAttributeDefinition.SettingsId` to `DbvAttributeSettings.Id` in `Settings`.
Settings links can be absent or unresolved. The settings row preserves the raw
value type code. `SpecialFlag` decodes 0 and 1 and is null for other values. The
flag controls whether part attributes affect numbering and whether drawing
attribute values appear in Document manager.

`Db1Document.ReadAttributeChoices(schema)` uses the corresponding environment schema
to resolve stored option values from active model tables 38 and 48. The attribute name
must match exactly, and the table 48 value must have type 0 and be a signed 32-bit
integer matching the choice's `ValueCode`. A match includes the model object ID in
`Assignment.FatherId`, the stored numeric value and the definition and label from
the schema. The method returns only unambiguous matches for explicitly stored values.

`Db1Document.ReadAttributeReferences(schema)` reads active numeric and string attribute
associations. `ValueRow` is the unique active row linked from table 48 or 49, when
available. A name in that row takes precedence. Otherwise a unique name with the
same `NameCode` is used, considering stored names in the model and names in the optional
environment schema. The code starts at zero and adds each stored name byte to the
previous code multiplied by 65,599, modulo 2^32. Unresolved or ambiguous names have a
null `Name`. A name match supplies a name only. The linked value row may still be null.

`Db1Document.ReadProjectInfo()` reads the active project record from the
1392- or 1536-byte layout of table 34. It exposes the saved project number,
name, address fields, dates as text, and other project text. The optional
`Description` comes from the active `ProjectDescription` attribute in tables
39 and 49. The original table 34 row remains available through `Row` and the
project GUID through `Db1Document.ModelGuid`.

`Db1Document.ReadBasePoints()` reads active 928-byte rows from table 130.
Each point exposes its identity, names, saved coordinates, model location and
angle to north. `Db1ProjectInfo.ProjectBasePointGuid` exposes the project base
point reference from the 1536-byte table 34 layout. A base point marked
`IsProjectBasePoint` is the unique match for that reference.

`Db1BasePoint.ToBasePointCoordinates()` converts global model XYZ to
easting, northing and elevation. `ToModelCoordinates()` applies the inverse.
Both use millimetres. The conversion uses the stored model location, angle
to north and base coordinates.

`TeklaModel.ProjectInfo`, `PhaseDefinitions` and `BasePoints` expose the
same saved metadata on the decoded model. The `ToJson` and `WriteJson`
overloads with `includeProjectMetadata: true` include available
`projectInfo`, `phaseDefinitions`, `basePoints`, `referenceModels` and
`planning` in native model JSON. The `planning` section contains `tasks`,
`dependencies` and `workTypes` in their native file order. When present, `scenarios` lists
the saved scenarios with their IDs, available names and directly linked task IDs.
Task `memberIds` preserve the saved relation order and can refer to objects or child tasks.
Dependency endpoint IDs are preserved even when they do not resolve in
the file. A dependency's `type` and a task's `dependencyBehavior` use their
saved numeric codes. Optional values are omitted when unavailable.

`Db1Document.ReadTaskScenarios()` and `TeklaModel.TaskScenarios` read the
active scenario objects in table 92 order, including those with no tasks.
A scenario must link uniquely to a table 91 definition of scenario kind.
`TaskIds` lists the active, directly linked tasks once each, in first relation
order. If one task is linked to several scenarios, each scenario retains that
link and the task's single `ScenarioId` remains null.

`Db1Document.ReadTasks()` and `TeklaModel.Tasks` read the active planning tasks
from the 332-byte layout of table 87. They expose names, planned and actual dates,
and directly assigned objects, including child tasks. Dates use the stored Unix
seconds and return null for a zero value. A task's scenario resolves through its
table 16 membership and a hierarchy definition of the task scenario kind.
The task also exposes the linked scenario name and completion percentage.
`ScenarioNameAttribute` reads the saved `SCENARIO_UDANAME` text independently
of membership. It returns null when the attribute is missing, empty, or
ambiguous. Native planning JSON writes it as `scenarioNameAttribute` when present.

`ObjectGuid` identifies the task across saves when its table 1 identity
resolves uniquely. `ActivityCode` exposes the saved Task Manager activity code.
`ExternalIds` lists each complete `system:id;` entry in file order,
including duplicates and unfamiliar system codes. Tekla uses `MSP` for
Microsoft Project and `PP` for Primavera. `ExternalIdText` preserves the
stored text, including a partial final entry.

The completion percentage is the value stored on the task row.
`TrackingMode` returns the explicitly stored Automatic, Manual, or
LinkedToObjects mode. Older saves may contain `LegacyAutomaticCompletion`.
The reader exposes both values independently, so the legacy flag does not
substitute for a missing mode. `HasFixedScheduleEnd` distinguishes fixed start
and finish from fixed start only. `IsScheduleLocked` is the task's saved lock.
`DependencyBehavior` gives the allowed direction for dependent task changes.
These attributes return null when absent, conflicting, or unrecognized.
`ScheduleRowIndex` exposes the saved Task Manager display position when available.
The native task list remains in file order.

`TeklaModel.GetTaskMembers(taskId)` splits saved member identifiers into
active child tasks and object assignments. Both lists keep first assignment
order without duplicates. A child link can cross scenarios, and unresolved
object IDs stay available to callers.

`TeklaModel.GetTaskObjectDates(taskId, workTypes)` reads the dates saved on
directly assigned objects. It uses the task's work type code to select the
four attribute names from the supplied `TaskWorkTypeCatalog`. The numeric
attributes hold whole Unix seconds. Zero, missing and conflicting values
leave that date unset. Each object with at least one date appears once in
saved assignment order. Durations and dates on the task itself are separate.

The task's `Description` and `Url` resolve the saved table 50 string references.
An empty stored string is preserved and an unresolved initial identifier returns
null. A damaged referenced chain raises `InvalidDataException`.
`IsCritical` and `IsLocal` reflect the stored 0 or 1 flags, with null for
unsupported flag values.

`Db1Document.ReadTaskDependencies()` and `TeklaModel.TaskDependencies` read
active dependencies from the 36-byte layout of table 88. They expose both
task IDs in stored order, the timing constraint, signed lag in whole hours,
and the saved locality flag. The GUID comes from the matching table 1 object
when it resolves uniquely. The modification journal can also resolve code
98 events to saved task and task dependency rows through their time markers.

`Db1Document.ReadTaskWorkTypes()` and `TeklaModel.TaskWorkTypes` read active work
type objects from table 90, including the saved name and resolvable object GUID.
Matching code 98 journal events resolve to these rows as well.
`Db1Task.WorkTypeCode` exposes the task manager's inline `TASK_WORKTYPE` string assignment.
Pass the model's `Worktypes.xml` stream to `TaskWorkTypeCatalog.Read()` and use
`FindByCode(task.WorkTypeCode)` to get the display name, report property, quantity
and hours, and the linked date attributes. The catalog's quantity per hour is the
configured rate. A missing catalog entry leaves the saved code available.

Pass the model's `WorkTypeProperties.xml` stream to
`TaskWorkTypePropertyCatalog.Read()` and call `FindByName(workType.ReportProperty)`
to retrieve the display label, unit label, property type and visibility.
The lookup checks exact display and report names in saved order. Calculation
entries expose the saved expression as text. Repeated entries remain in
`Properties` in file order.


The task also exposes its saved `WorkTypeName`, `WorkQuantity`,
`PlannedProductionRate`, and `PlannedWorkDuration` from the task manager's
attributes. These values remain available when the catalog is missing or has
changed. `PlannedWorkAmount` and `ActualWorkAmount` come directly from the
task row in native units, including finite zero values. Missing, conflicting,
or non-finite work attributes are returned as null.

The task manager also saves `ActualProductionRate` in work type units per
hour and `ActualCompletedWorkload` in work type units for task-level
tracking. `PlannedPartsWorkHours` and `ActualPartsWorkHours` give the
saved sums of working hours across assigned objects. `PlannedPartsWorkload`
and `CompletedPartsWorkload` give the saved workload of assigned objects
with a planned or actual finish, respectively. These quantities use the work
type's report units. The reader returns the saved values without recalculating
them from the schedule or from the assigned objects.

`Db1Task.ContractorCode` and `ContractorName` expose the saved contractor
assignment. Pass the model's `Contractors.xml` stream to
`TaskContractorCatalog.Read()` and use `FindByCode(task.ContractorCode)` to
resolve the current catalog entry. A missing catalog entry leaves the
saved code and name available.

Pass the model's `nonworkingdays.nwd` stream to `TaskCalendar.Read()` to
read its weekly shifts and dated working or non-working exceptions in
file order, including saved weekly and yearly recurrence rules. Version
2.0 dates have UTC kind. Version 3.0 dates are local wall times with
unspecified kind. Resolve them with the model's time zone when comparing
them to UTC task dates. The reader retains the saved rules and intervals,
including split shifts.

`TaskCalendar.GetWorkingTime(start, end)` sums saved working shifts inside
the supplied range of local wall times. For version 2.0, pass the model's
time zone to convert the saved UTC events. A dated exception replaces the
regular shifts for that date, and a non-working exception clears the shifts
accumulated for it. Recurrences use the Task Manager rule that tests the
unscaled week or year against `UNTIL` and then applies `INTERVAL` to the
occurrence date. An empty weekly template uses the standard weekday shifts
08:00–11:00 and 11:30–16:00. A partial template uses its first working
day's shifts for unspecified days.
For dated exceptions, a recurrence with `COUNT` or `UNTIL` requires a saved
`INTERVAL` to take effect. An exceptional span starts on the specified date
and applies to one additional date for every full day of its duration.

`TeklaModel.ResolveTaskHierarchies(scenarioId)` resolves hierarchy by saved
scenario. Pass null for all groups or zero for unassigned tasks. Each group
gives its native task rows, ordered roots, resolved children and the number
of links omitted due to competing parents, cycles, self links or links
across scenarios. A set of siblings uses saved display order when every
sibling has a distinct saved index. Otherwise, roots follow file order and
children follow relationship order. Cycles are broken in file order.

`TdbSceneOptions.IncludeTaskSchedule` maps these hierarchies into IOScene
schedules. The scene adapter includes assembly descendants, elements owned
by assigned components, and positively identified reference objects from
the included caches. Each scenario becomes a schedule, and tasks without a
resolved scenario use a separate schedule. Set `TaskScenarioId` to export
one scenario. Use zero to select tasks without a resolved scenario.

`Db1Document.ReadReferenceModels()` and `TeklaModel.ReferenceModels` read the
active 361-byte records in table 55. A record exposes the saved source path,
scale and base point GUID. The active table 1 object supplies the reference
object's GUID. Unique table 3 and 47 rows supply its location and
directions in the global model system. A unique active table 141 row supplies
the assigned `PhaseNumber`.
`Db1ReferenceModel.TryGetPlacement()` returns the resolved origin in global
model millimetres and three scaled directions. The origin already includes
placement from a saved base point. The third direction is the cross product
of the two stored directions, scaled by the same factor as the first two.
The method returns false for unresolved, non-finite or degenerate input,
including non-positive scale.

`Db1Document.ReadReferenceModelObjectIdentities()` and
`TeklaModel.ReferenceModelObjectIdentities` join active table 75 rows to
their active table 1 objects. Each result contains the stored object ID,
Tekla object GUID and, for the supported IFC layout, the source `IfcGlobalId`.
The IFC GlobalId belongs to the source model and can repeat across references.
`ReferenceModelId` links the child to its saved reference model through a unique active
type 48 relation in table 16. The relation's first endpoint identifies the reference
model in tables 1 and 55, and its second endpoint identifies the child. An identity
with an unresolved owner remains available with a null `ReferenceModelId`.
`TeklaModel.GetReferenceModelObjectIdentities(referenceModelId)` selects the children
of one insertion. Both collections retain table 75 order.

`Db1Document.ReadReferenceModelRevisions()` reads the active table 123
revisions in each reference model's table 102 list. The decoded model exposes
the same list through `GetReferenceModelRevisions(referenceModelId)`.
`Db1ReferenceModel.CurrentRevisionHash` preserves the hash stored in table 55.
An entry is marked `IsCurrentRevision` when its stored hash uniquely matches
that value in the model's own revision list.
Each revision includes its saved file name, import time and source file
modification time. The times are in UTC. `CachedRelativePath` gives the path
relative to the model folder for IFC, IFCZIP, DWG, DXF, SKP and OBJ revisions with a
supported hash. IFC inputs use the cache extension `.ifczip`.
`CachedTrimBimRelativePath` gives the expected `.trb` path for the same revision.
Open an available cache file explicitly using `TdbFile.Open`.

The legacy cache's `LegacyReferenceAttributesDocument.IfcGlobalIds` reads the
`GUID` attributes by foreign object key. The scene adapter uses these identities
where `foreignobjects.tsfodat` provides no IFC GlobalId. This retains identified
objects without geometry and preserves saved hierarchy and property links.
`tdbio info` reports how many recognized identities the attribute table contains.

`TrimBimDocument.ReadObjectGuids()` enumerates the stored source GUID vector
in file order. In IFC caches these are the expanded source IFC GlobalIds.
The vector can be empty. `Payload` retains the original file bytes.
`ReadObjectPlacements()` reads origins and two stored directions in source
coordinates, with origins in metres for IFC. Each placement exposes its cache
index and the source GUID when the IFC identity resolves.
`ReadObjectBoundingSpheres()` reads the saved center and the largest of eight
stored radii for supported DWG placements. Results keep the object index and
use cache coordinates and units.
`ReadObjectLabels()` enumerates the stored names, source classes and
descriptions by placement index. Missing or empty fields are null. Placements
with no stored text are omitted.
`ReadPropertySets()` enumerates stored sets with their placement indices, names,
and typed properties. A set can apply to several placements, and distinct sets
can have the same name. Text, integers, booleans and numeric values retain their
native types. Measurements retain their numeric values in the cache's units.
`ReadPropertyUnits()` reads an unambiguous IFC project's unit declarations.
Each declaration gives the source unit name and the multipliers from cache
units to the source unit and to coherent SI.
`ReadCoordinateReferences()` reads the saved world origin in metres and map
conversion parameters, including the CRS description and map unit when stored.
Map origin coordinates use the saved map unit. A missing direction defaults
to the map's east axis.
`ReadImportMetadata()` returns the saved importer fields in cache order.
The values include the plugin name, plugin version and converter version
when the cache records them. The model root exposes these fields in scenes.
`ReadObjectRelations()` reads the parent and child placement indices and
the stored relationship code. `IsHierarchy` covers codes 1–4. These include
decomposition, spatial containment, nesting and assembly aggregation.
`IsGroupMembership` covers codes 5 and 6, including IFC groups and systems.
`ReadObjectHierarchy()` resolves hierarchy parents in the native model and
reports how many objects lost a parent to a conflict or cycle. A spatial link
supplies the hierarchy parent when the object has no other hierarchy links.
`GetSpatialParentIndex()` reads the unique spatial parent separately.
`GetContainmentParentIndex()` uses the spatial link for level traversal when
available and stops at conflicting spatial links. The legacy reference scene
adapter uses the same resolver with the object keys it has mapped to indices.
`ReadPolygonMeshes()` enumerates the polygon mesh definitions. Each mesh
exposes mesh-local vertices and polygon contours with zero-based vertex indices.
Outer contours appear first, followed by hole contours. Each hole's
`OuterContourIndex` identifies its zero-based outer contour in that mesh.
Outer contours have a null `OuterContourIndex`. Vertices and indices are read
on enumeration.
Textured meshes expose `TextureCoordinates`. Meshes with saved vertex normals
expose `Normals`. The mesh index runs through plain, textured and normal-bearing
meshes in that order. Instances reference that combined index. A textured
instance's `TextureIndex` identifies the image returned by `ReadTextures()`.
`ReadPolygonMeshInstances()` links mesh definitions to object placements by
their vector indices. An object can have several instances, and instances can
share a mesh. Each instance supplies an origin and two directions in the
object's coordinates. Pass these to the corresponding
`TrimBimObjectPlacement.ResolveGeometryPlacement()` to compose the instance
placement with its object's placement. The result exposes the origin and all
three directions in cache coordinates. The optional coordinate scale converts
the origins into the caller's units without changing the directions.
Each instance's `Color` contains its palette RGBA when the palette is present.
An alpha of 0 is fully transparent and 255 is opaque. Instances that share a
mesh can have different colors.
`ReadGeometryLayerNames()` returns the saved layer names in vector order.
The `LayerName` of a polygon mesh or curve set instance resolves its own
layer index against this vector. Instances that share geometry can belong
to different layers. When the vector is absent or empty, `LayerName` is null.
`tdbio info` reports the nonempty vector as `geometryLayers`.

Older reference caches in `RefCacheFolders` store layers, materials,
geometry instances, definitions and images in separate gzip files. Open
the tables using their saved file names. Match `LegacyReferenceInstance.LayerId` and `MaterialId`
to the corresponding `Id` values in the same cache directory. Material
colors are stored as RGBA. Layer names retain their saved text and
`StateCode` retains the raw saved number. Instance positions and directions
are in cache coordinates. An instance also exposes the saved geometry
definition and foreign object keys. `tdbio info` reports the table row count
and lists the layer names for a layer table.

`LegacyReferenceHierarchyDocument.Relations` preserves the stored relationship
codes. Code 2 records spatial containment. Codes 3 and 4 can each carry IFC
aggregation or nesting relationships. Codes 5 and 6 record group membership.

`LegacyReferenceAttributesDocument.CoordinateReferences` returns saved project
coordinate references from `attributes.tsfodat` in table order. Each entry
contains the owning foreign object key, the world origin in metres and the map
origin in its saved map unit. The axis components retain their stored values.
The scene attaches coordinate reference properties to the linked model root
and converts map coordinates to metres when the map unit is known. Geometry
positions continue to use the saved model coordinates and reference placement.

`LegacyReferenceAttributesDocument.GridAxes` returns labeled straight axes
with their foreign object keys and geometry-local endpoints in millimetres.
`ResolveGridPlacements()` matches all axes of an object to a complete line
definition and returns the saved instance and matching axes in attribute order.
Endpoints may appear in either direction. They are compared in metres after
rounding to nine decimal places. Set `TdbSceneOptions.IncludeReferenceGridAxes`
when including reference models to draw matched grid lines and their labels
at the saved instance and reference placements.
If `definitions.tsfodat` is missing but the instance table is still available,
`ResolveZKitGridPlacements()` uses the saved affine frame and checks the placed
endpoints against the ZKit float offsets. Each drawable must match the instance
ordinal and its object, material and layer keys. The result keeps the original
axis frame separate from the already placed ZKit geometry instance.
When the instance table is also missing, `RecoverZKitGridPlacements()` uses the
oriented box directions and seeks a translation consistent with ZKit rounding.
Every attribute axis must match a distinct saved line. The result exposes those
original ZKit segments in cache metres and in axis attribute order.

`LegacyReferenceAttributesDocument.ReadMechanicalFastenerIds(objects)` identifies unclassified
foreign objects with matching IFC GlobalIds and a unique saved `IfcMechanicalFastener` property set
containing positive nominal diameter and length. The scene adapter assigns them the
`IFCMECHANICALFASTENER` category.

`LegacyReferenceObjectsDocument.OrientedBounds` exposes saved boxes by foreign
object key. The origin and local limits are in metres. The local Y direction
is the cross product of the stored X and Z directions in that order. Empty
and malformed boxes are omitted. The scene reports the three dimensions in
the source cache's frame as element properties.
`LegacyReferenceObjectsDocument.Measurements` returns volumes in cubic metres
and saved volume centroids and axis-aligned bounds centers in cache metres.
The scene exposes the bounds center with the saved mesh measurements. It uses
the volume and centroid from this record for objects without calculated
geometry attributes in `attributes.tsfodat`.

`LegacyReferenceObjectsDocument.DiagonalBounds` returns the signed offsets of
the eight diagonal support planes in extended records. They are measured in
metres from the axis-aligned bounds center along the unit cache diagonals.
For example, the +++ plane offset is the maximum projection of a mesh point
relative to the center on the direction (1, 1, 1) / √3. The native reader
omits the diagonal bounds when an offset or the center is nonfinite.

`LegacyReferenceDefinitionsDocument.Meshes` returns stored polygon meshes
with 32-bit vertex indices, including hole contours and their outer contour
indices. Mesh vertices and normal vectors are read as saved doubles. UVs
are float pairs. `CurveSets` exposes saved lines, points and circular arcs
in double precision, including the envelope radius when stored. The scene
adapter uses saved axes when an older reference object has no other renderable
geometry. It places the curves with the saved transform and color and reports
a warning for the axis-only display. When all shown axes of an object have
the same positive, finite envelope diameter, the scene lists it in metres
under Saved axis geometry. Unsupported definitions are reported separately.
The legacy object reader recognizes the saved IFC classes for reinforcing
bars, reinforcing meshes and grids. `UnsupportedDefinitionCount` counts
unhandled entries in the definition table.

`LegacyReferenceAttributesDocument.ResolveCustomProfiles(instances, definitions)`
joins custom extrusion attributes to their saved mesh instances. It returns
the outer contour and holes in the nominal start face's saved order when a
single face at each nominal end has matching contours. The comparison permits
0.1 mm per coordinate and accepts reversed winding, rotated starting vertices,
and reordered holes. Profile coordinates are local to the saved extrusion
frame, in millimetres. Use the saved mesh for the complete geometry.

Open a legacy cache's ZKit geometry table with `TdbFile.Open` to read its
saved triangles, lines and axis paths. The mesh positions are offsets in
metres from a cache-space origin. Triangle indices refer to corners, each
with its own position and normal index. `LegacyReferenceZKitMesh.FirstEdges`
and `SecondEdges` return the two saved polygon edge groups in file order.
Each edge holds two vertex indices and two associated normal indices.
The groups preserve the stored classification independently of the angle
between the normals. `AxisEnvelope` gives the saved approximate envelope for a
mesh, with a diameter and two axis endpoints. The diameter and endpoint
offsets from `Origin` are in metres. `UnparsedTrailer` retains the original
bytes for unsupported trailers or envelopes with invalid values.
The drawable link table
(`objects.tsfodat`) identifies the foreign object, layer and material for
each ZKit key. `ReadPlacedInstances()` returns those links as identity
instances because ZKit coordinates already include the saved placement.
`ReadCurveDefinitions()` enumerates saved paths and lines from drawables
without triangles. The scene adapter uses these two tables when the
ordinary definition and instance pair is incomplete. For materials that require
texture coordinates, this fallback displays the saved colors and reports
that texture coordinates are unavailable. Use the ZKit document's
`CreateTriangleLookup(instances, drawables)` with the other tables from the
same cache to match saved triangles to a mesh definition. `ResolveTriangles`
returns definition vertex indices in triangle order and their surface area in
square metres. It requires matching drawable identities and placed vertices,
and agreement across all instances. Near the rebased origin it also accepts
rounding at the scale of the saved axis span if the saved edge buffers match
the complete source contour edge set. When ZKit stores fewer positions than
a textured definition, the lookup follows the definition's face order and
uses the corner indices of each face to preserve UV seams. Each triangle must
have the face winding and together the triangles must reproduce the directed
boundary, including hole edges. If the only difference is a straight edge
that spans a chain of source vertices, the lookup can split the saved
triangle along that chain and restore the original UVs. A chain with more
than one intermediate vertex must follow a source coordinate axis.
For several such edges, the lookup checks that the directed intervals cancel
on each exact coordinate line and retains every original boundary vertex
involved in the subdivision.
If the vertices differ perpendicular to the face projection, the lookup
can apply the same check in that projection and in the stored ZKit positions.
Both must describe the same ordered straight chains. The result retains
the original three-dimensional coordinates and UV indices.
For one omitted corner where the source projection is also bent, the
lookup can use the shorter edges when both are present in the ZKit edge
table and their saved positions subdivide the straight triangle edge.
If a following contour shares the same vertex indices as a hole, the
lookup can close the first face before consuming triangles that belong
to the following contour. Each face must match its own directed boundary.
If the boundary is still incomplete, the lookup can retain a stored
zero-area triangle whose original vertices give it positive face winding.
The recovered mesh must still pass contour and placement checks.
For a folded pair of triangles, the lookup can replace their shared diagonal
when the replacement preserves the boundary and both triangles face the
same way as the source contour. The four vertices must share a constant
source coordinate or admit a common plane within their single-precision rounding cells.
In the second case, all stored corners must share a normal and its
single-precision rounding cell must contain a direction that supports the plane.
For a folded fan, the lookup can follow a unique sequence of diagonal
exchanges when one saved plane supports the entire resulting patch.
A triangular gap can be closed if two sides are exposed triangle edges
and the remaining side is recorded in the ZKit edge table.
When contour triangulation omits faces
from an untextured definition, the scene uses those triangles if they cover
more area.
`UnsupportedDrawableCount` counts
unhandled entries in the ZKit geometry table.
A material's `TextureId` identifies the encoded image in
`LegacyReferenceTexturesDocument`.

With reference exports enabled, the scene reader uses an older reference
cache when the current TRB8 file is absent. It looks in `RefCacheFolders`
under the model directory and then its parent. A cache directory name has
a numeric prefix followed by an underscore and the current revision hash.
The reader requires a unique match in the selected location. It preserves
mesh and curve instances, transforms, colors, layer names and supported images.
Scene diagnostics report omitted geometry. `TdbSceneResult.ReferenceCacheFiles`
lists the cache paths consulted during conversion.

`LegacyReferenceInfoDocument` exposes the saved UTF-8 import messages and
object counts by class group and code from `info.tsfodat`. The saved histogram
can omit classes. `PrimitiveCounts` gives the saved totals for triangles,
both edge groups and indexed line segments across ZKit mesh drawables.
`SavedBounds` gives the importer's axis-aligned extents in cache coordinates
and metres, when present. `tdbio info` reports the message, class row and
unsupported record counts, the saved primitive totals, and whether saved
bounds are present.

`LegacyReferenceSolidsDocument.Solids` returns the saved polygonal records
with kind 2 or 3. Each record has its own key and an `ObjectId` in the
foreign object table. The vertices retain their stored XYZ positions. The
exterior contours are in face order, followed by holes that refer to the
corresponding exterior using `OuterContourIndex`. Empty geometry records
remain in the list. Use `tdbio info` for counts of records, faces and holes.
The geometry can differ from the display geometry in the instance tables.

`ReadCurveSets()` enumerates the saved line segments and circular arcs.
Arc parameters are stored in local coordinates with a sweep in radians.
`ReadCurveSetInstances()` links a curve set to its object, local placement and color.
Resolve its placement with the same method as a polygon mesh instance.
`TrimBimSceneReader.Read(path)` in `TdbIO.Scene` converts polygon meshes and curve
sets to an IOScene document. TrimBIM and older reference arcs are sampled
with a maximum 5-degree step and a 0.5 mm chord-error target in placed scene metres,
subject to the existing cap of 720 segments per arc. Shared curve geometry is sampled
for the largest visible placement of its cache, including the saved reference scale. The adapter preserves shared meshes, holes,
instance placement, RGBA, vertex normals and embedded textures. It uses source
IFC GlobalIds for identity, saved names for display, and source classes as
scene categories. Saved descriptions appear in the TrimBIM property set.
Objects carry a shared Geometry layer property set for each distinct saved
layer name of their polygon mesh and curve set instances, including in
metadata-only reference scenes. Layer membership is object-level metadata;
objects with instances on several layers retain all their names.
The adapter also carries over saved property sets. It exports measurements in
coherent SI for kinds with a resolved project declaration. Otherwise the
stored measurement is displayed as text.
These fields are also available when a DB1 scene includes the saved cache
as an external reference. The scene tree uses unambiguous hierarchy relations,
giving decomposition and nesting precedence over spatial containment.
Group members carry a shared property set with the group's display name and
its IFC GlobalId when available. An element can belong to multiple groups.
IFC building storeys become levels. An element's spatial containment determines
its level when present. Otherwise the scene follows its ancestors to a storey.
Levels use the saved placement height in scene metres. An identity placement
leaves elevation unspecified because the cache uses the same form for a
missing placement. Linked levels are local to each linked model. A tilted
reference keeps its level assignments with unspecified elevations.
The model root carries the coordinate reference as properties. Geometry positions
use their saved model coordinates and the linked model's placement when applicable.
Scene export approximates circular arcs as line segments
and displays coincident line endpoints as points.
Coordinates default to metres for IFC-derived caches. Pass `metresPerUnit`
when the cache uses another known scale. The result reports faces that could
not be triangulated. The CLI accepts `.trb` for scene JSON and HTML output.
`OwnerId` gives the stored identifier for the table 62 owner record.

Each JSON reference uses the saved model identifier and source path.
Its `modelLocation` uses global model millimetres. `phaseNumber` is included when
the phase assignment resolves. The `revisions` array
preserves the saved list order and includes the expected relative cache paths for supported formats.

`ReferenceModelVisibility.ReadVisibleGuids()` reads the visible reference GUIDs
from an explicitly supplied `xs_user.*` settings file. Match the result
against `Db1ReferenceModel.ObjectGuid`. This visibility belongs to the
selected user settings file. The reader accepts both explicit hidden entries
and files containing no reference visibility entries.

`XsUserSettings.ReadCurrentPhaseNumber()` reads the number saved in `PHAS` from
an explicitly supplied `xs_user.*` file. It returns null when the record is
absent and reports the offset and line of an invalid or repeated record.
Match the number against `Db1PhaseDefinition.PhaseNumber` to look up the
corresponding definition in the model.

`Db1Document.ReadPhaseDefinitions()` reads the phase ID, number and name from
the supported 992-byte rows of an unkeyed section. Each definition retains
its original row. Table 141 references the phase number in object assignments.
For active definitions, `Comment` resolves the unique saved `COMMENT`
attribute through tables 39 and 49 when both rows are active.

`Db1Document.ReadOwnerRecords()` reads active table 62 records of 164 or 180 bytes
in file order. Match `Id` to the stored `OwnerId` of an object, attribute or reference revision row.
Both layouts have 80-byte text fields `Text4` and `Text84`. The 180-byte layout
also has a network-order `Guid` at body offset 164. The original `Row` keeps the
stored bytes and transaction identifiers. Owner text may contain personal
information and is available through this explicit read.

After the GUID records of a DBV@ file come little-endian 32-bit words, from offset
`52 + Name.Length + 24 * GuidRecords.Count` of `Payload`: `B`, `C`, the length `K`, the `K` words of `L1`, the `K`
signed words of `L2` and the six words `T[0]` to `T[5]`. Warnings and errors name them like this. `BaseOffset` is `B`,
`CurrentOffset` is `T[1]` and `LastEventOffset` is `T[4]`. The reader warns when `C` is not 5, `T[1]` is not
`B + 32 * K`, `T[2]` or `T[3]` is not 0, or `T[4]` is not `T[1] - 32`. It rejects a file where `T[0]` differs from
`ListHeader[3]`. `T[5]` is the number of C9 records.

`ReadTransactionSteps()` reads `L1` and `L2` in file order. Each `DbvTransactionStep` contains
`GuidRecordIndex` (a 1-based index in `GuidRecords`), `StartTimeId` and `NextTimeId`.
The first counter is `BaseOffset` and each step advances it by `32 - L2[i]`. A positive step covers the
half-open interval from its start to its next counter. Malformed step data throws when requested.

The walk of a model database starts at its first table section and must end exactly at the end of `Payload`; a section
without a key after one with a key, a gap or bytes after the last section is an error. Use
`ReadTransactionIndex()` to read the TimeId counter before the tables.

## Decoded table rows

Typed record structs decoded from the row bodies of the most common model database table sections:

| Type | Table Key | Size | Contents |
| --- | --- | --- | --- |
| `ObjectRow` | 1 | 72 | `Id`, `ParentId` (`kuuluu`), `AssemblyId`, `Guid` (128-bit RFC 4122), `Type`, `Subtype`, `ExternalType`, `Mask1`, `Mask2`, `ObjFlag`, `OwnerId`, `PrivilegeId`. |
| `AssemblyRow` | 2 | 92 | `Id`, `Type`, `Class`, `MainPartId` (`dum`), `Lot`, `Name`, `Flags`, `MainPartByUser`. |
| `CoordsysRow` | 3 | 40 | `Id`, `AttrId`, origin coordinates `X`, `Y`, `Z`, `Length`. |
| `PartRow` | 10 | 64 | `Id`, `PartAttrId`, `PositioningAttrId`, `StartPointId` (`p1`), `EndPointId` (`p2`), `GeometryTreeRootId`, `CoordsysAttrId`, `Reserved`, local coordinate system `CoordsysX`, `CoordsysY`, `CoordsysZ`, `Length`. |
| `PointRow` | 13 | 32 | `Id`, `Visibility`, 3D coordinates `X`, `Y`, `Z` in millimeters. |
| `RelationRow` | 16 | 60 | `Id`, `Type`, `Id1`, `Id2`, `Guid` (string), `Flags`. |
| `WeldingRow` | 20 | 24 | `Id`, `CommonAttrId`, `Seam1Id`, `Seam2Id`, `CompoundSeam1Id`, `CompoundSeam2Id`. |
| `DrawingRow` | 27 | 256 | One drawing of the model database: `Id`, `ObjType` (34 in the samples), `Mark`, `CreatedAt` and `ModifiedAt` (Unix seconds), `FileName` (the `.dg` file next to the model database) and `TypeName`. |
| `GeometryPointListRow` | 36 | 456 | `Id`, `BlockIndex`, `HasEndMarker` and up to ten points with coordinates, a code and four parameters per point. |
| `NumAttrRow` | 38 | 24 | `Id`, `AttrId`, `FatherId`, `OwnerId`, `Flags`, `NameId`. |
| `StrAttrRow` | 39 | 24 | `Id`, `AttrId`, `FatherId`, `OwnerId`, `Flags`, `NameId`. |
| `PartAttrRow` | 44 | 372 | `Id`, `ObjType`, `FormType`, `ObjClass`, `ClassText` (also returned by the legacy `Prefix` property), `Raw12`, `AssStartNo`, `Flags`, `NPoints`, `PartFlags`, `Name`, `Profile`, `ParameterStringId`, `AssemblyPosition`, `AssemblyName`, `Material`, `Finish`, `AssemblyType`, `PourPhase`. |
| `WeldSeamAttrRow` | 46 | 104 | `Id`, `Size` in millimetres and `TypeCode`. |
| `NumAttrAttrRow` | 48 | 44 | `Id`, `Type`, `Value` (double), `Name`, `PrivilegeId`. |
| `StrAttrAttrRow` | 49 | 120 | `Id`, `Type`, `Name`, `Value` (string), `ValueId`, `PrivilegeId`. |
| `StringPoolRow` | 50 | 45 | `Id`, `NextId`, `HashId`, `RefCount`, `Text`. |
| `ReferenceModelRow` | 55 | 361 | `Id`, `SourcePath`, `Scale`, `RevisionListId`, `CurrentRevisionHash`, `BasePointGuid`. |
| `PartNumberingRow` | 94 | 68 | `Id`, `SeriesId`, `StartNumber`, `FPos`, `MultiFPos`, `Prefix`. |
| `AssemblyNumberingRow` | 95 | 76 | `Id`, `SeriesId`, `StartNumber`, `FPos`, `FamilyFPos`, `QualifierFPos`, `MultiFPos`, `Prefix`. |
| `ReinforcementNumberingRow` | 96 | 44 | `Id`, `PositionNumber`, `StartNumber`, `Prefix`, and `Field4` (raw). |
| `WeldCommonAttrRow` | 98 | 116 | `Id`, `ReferenceTextId` and `StoredDirection`. |
| `ObjectNumberingRow` | 105 | 12 | `Id`, `Field4` (raw), `NumberingEntryId` (offset 8). `NumberId` and `NumberingGroup` retain their positional values. |
| `BoltRow` | 107 | 24 | `Id`, `BoltAttrId`, `PositioningAttrId`, `FirstPointId` (`p1`), `SecondPointId` (`p2`), `PolygonId`. |
| `BoltAttrRow` | 108 | 316 | `Id`, `PointCount`, `Text50`, `Text94`, `Standard` and nominal `Diameter` in millimetres. |
| `BoltHoleSettingsRow` | 152 | 28 | Definition ID, stored type code and X/Y hole allowances in millimetres. |
| `PositioningRow` | 119 | 52 | `Id`, plane and depth codes and offsets, and the remaining stored fields by body offset. |
| `PartGeometryNodeRow` | 127 | 24 | `Id`, `KindCode` and `Field16`. For codes 1 and 3, `PointListId` resolves the field as a table 36 reference. |
| `ObjectModificationRow` | 132 | 20 | `ModificationId`, `Id`, `ModType`, `DependencyId`, `ModTime`. |
| `BoltHoleRow` | 140 | 48 | `BoltId`, `No`, `PartId`, `PointZ`, `Length`, `LongHoleDir`, `LongHoleType`, `ShorteningLength`. |
| `ObjectPhaseRow` | 141 | 8 | `ObjectId`, `PhaseNumber`. |
| `BoltHolePointsRow` | 142 | 60 | `BoltId`, intermediate coordinates `IntPoint1X`, `IntPoint1Y`, `IntPoint1Z`, `IntPoint2X`, `IntPoint2Y`, `IntPoint2Z`, `NumHoles`. |

The text values of a decoded row are zero-terminated in the encoding of the system that saved the
model, and nothing in the file names that page. Without a given encoding each value is `ascii` or `utf-8` when its bytes
are, else it is read in `cp1251` or `cp1252`, the page chosen once for the whole file from all such values of the typed
tables. A byte the chosen page does not define is an `InvalidDataException` at its offset in the row body. Every
record struct with text also has `Decode(ReadOnlySpan<byte>, Encoding)` to read the values in a given encoding; given a
body alone, without its file, it chooses the page from the bytes of each value.

## Object model

High-level connected object model produced by `Db1Document.ReadModel()`:

| Type | Use |
| --- | --- |
| `TeklaModel` | Decoded object graph: `Document`, `ModelGuid`, `Assemblies`, `Parts`, `Bolts`, `Welds`, `Reinforcements`, `Objects`. Fast lookup methods: `FindObject(id/guid)`, `FindPart(id)`, `FindAssembly(id)`, `FindBolt(id)`, `FindWeld(id)`, `FindReinforcement(id)`. `GetAttributeReferences(objectId)` returns the active associations by stored object ID. JSON serialization: `ToJson(indented)` and `WriteJson(stream/writer, indented)`. |
| `ModelConnection` | A type-3, subtype-0 object with a unique active 104-byte table 6 record. `Number` is the stored component number and `Name` is the saved label when available. Access connections through `TeklaModel.Connections` or `FindConnection(id)`. |
| `ModelMacroComponent` | A type-4, subtype-0 object with a unique active 36-byte table 37 record, a positive component code at byte 16 and the value 896 or 897 at byte 20. Access macro components through `TeklaModel.MacroComponents` or `FindMacroComponent(id)`. |
| `ModelObject` | Base entity: `Id`, `Guid` (RFC 4122), `Type`, `Subtype`, `Phase`, `ParentId`, `AssemblyId`, `StringAttributes`, `NumericAttributes`, `GetStringAttribute(name)`, `GetNumericAttribute(name)`. |
| `ModelAssembly` | Assembly, cast unit or reinforcement assembly. Includes `ParentAssemblyId`, `ParentAssembly`, `Subassemblies`, `Name`, `Prefix`, `StartNumber`, `PositionNumber`, `AssemblyType`, `Class`, `MainObjectId`, `MainObject`, `MainPart`, `Secondaries`, `Parts`, `Bolts`, `Welds` and `Reinforcements`. |
| `ModelPart` | Structural part: `Name`, `Profile` (resolved with parameter strings), `Material`, `Prefix`, `StartNumber`, `PositionNumber`, `FabricationPositionNumber`, `Mark`, `Class`, `Finish`, `Assembly`, `IsMainPart`, `StartPoint`, `EndPoint`, `Length`, `LocalFrame`, `StoredGeometry`, `CoordinateSystem`, `Bolts`, `Welds`. |
| `ModelBolt` | Bolt group: `FirstPoint`, `SecondPoint`, `ConnectedParts`, `Holes`, `HoleSettings`, `Positions`, `StoredPointList`, `Assembly`. |
| `ModelWeld` | Structural weld: `CommonAttrId`, `Parent`, `Assembly`, `ConnectedParts`, `ReferenceSegment`, `SeamSegments`. |
| `ModelReinforcement` | An active type-47 object with identity, hierarchy, optional `Numbering`, `Assembly` resolved from its saved assembly identifier, and optional `HostId` and `Host` from its explicit relationship. |
| `ModelPourObject` | An active type-90, subtype-0 object from `TeklaModel.PourObjects` or `FindPourObject(id)`. Exposes optional `Class`, `PourType` and `PourUnitId` from table 100 and `RelatedObjectIds` from active type-99 relationships. |
| `ModelPourUnit` | An active type-101, subtype-0 object from `TeklaModel.PourUnits` or `FindPourUnit(id)`. Exposes `PourObjectId` from table 135, when present. |
| `ModelPoint` | 3D coordinate point in millimeters: `Id`, `X`, `Y`, `Z`. |
| `ModelCoordsys` | Local coordinate system origin and scale: `Id`, `X`, `Y`, `Z`, `Length`. |
| `ModelPartFrame` | Part origin in model millimetres from table 10 and both stored axis vectors from the referenced table 47 row. |
| `ModelBoltHole` | Bolt hole penetration: `No`, `PartId`, `Part`, `PointZ`, `Length`, `LongHoleDir`, `LongHoleType`, `ShorteningLength`. |
| `ModelBoltHoleSetting` | One stored group setting: selection bit, definition ID and optional resolved definition. |

For an assembly, the assembly word at offset 8 of its table-1 object row identifies the enclosing
assembly when it holds a positive ID different from the assembly's own ID.
`ParentAssemblyId` preserves the saved reference. `ParentAssembly` and `Subassemblies` expose
resolved links in file order. A missing parent or a cycle leaves the affected links unresolved.
Native JSON exposes `parentAssemblyId` and `subassemblyIds` when present.
IOScene and IFC assembly export use the resolved hierarchy. IFC folds direct parts and direct subassemblies into the same aggregation relationship and assigns only root assemblies to the storey. Child placements refer to their aggregate parent, retaining the initial world coordinates. Duplicate assembly and part IDs export the canonical row returned by the model lookups; the native rows are retained. Duplicate part membership is emitted only once, and the same canonical part policy applies when assembly export is disabled. Unresolved parents remain roots; disabling IFC assembly export keeps parts directly in the storey. The HTML viewer shows the enclosing assembly in the element properties and groups the list by category.

Table 6 stores a connection's primary object ID at byte 16 and its first secondary object or point ID
at byte 20. `PrimaryObjectId` and `FirstSecondaryObjectId` keep positive references for missing objects.
`PrimaryObject`, `FirstSecondaryObject` and `FirstSecondaryPoint` expose the resolved entries.
Byte 24 stores the secondary object count, excluding a positioning point.
When the count exceeds one, an unkeyed section with 12-byte rows and descriptors `[1, 1, 1, 1]`
stores relation ID, connection ID and secondary object ID. The reader orders active rows by relation
ID. It accepts a list whose length and first object agree with table 6 and whose identifiers are
valid and distinct. If the list is missing or inconsistent, `SecondaryObjectIds` keeps the inline
object ID. `SecondaryObjects` resolves the available objects in that order. JSON carries
`storedSecondaryObjectCount` and the available `secondaryObjectIds`.

Byte 12 of table 6 holds the connection's string-pool name reference. `NameStringId` preserves
the positive ID and `Name` uses the complete resolved string value. JSON includes both when available.
Component records also include the resolved `stringAttributes` and `numericAttributes` from the model.

For recognized macros, the active type-4 rows in table 32 store the macro ID as the first endpoint
and the input ID as the second.
`InputObjectIds` contains distinct positive input IDs in file order, excluding self-references.
`InputObjects` resolves the IDs present in the model. Native JSON includes these references in the
optional `connections` and `macroComponents` arrays. Ownership still follows the saved object parent chain.
IOScene elements for parts, bolts, welds and reinforcement with a decoded component owner
share a `Component` property set with its ID, code and connection name when available.

For a connection or macro component, `StoredCoordinateSystem` exposes the unique active table 3
record keyed by the object ID. It retains the origin in model millimetres, the stored length and
the referenced axis ID. `StoredCoordinateAxes` exposes the two stored directions when that ID
resolves to a unique active table 47 row. Native JSON includes a `coordinateSystem` object with
the same data. A positioning point referenced from table 6 remains available as `FirstSecondaryPoint`.

Reinforcement uses the same table-1 assembly word for membership. A reinforcement object can be
the assembly's main object when its ID matches the reference in table 2 and its saved membership
points to that assembly. `MainObjectId` preserves the reference when it cannot be resolved.
Native JSON retains `mainPartId` and emits `mainObjectId` for a saved main reference without a resolved
part. It adds `reinforcementIds` for assemblies with reinforcement members.
IOScene uses the assembly as the reinforcement parent when the scene has no resolved host part.
Generated reinforcement geometry uses the membership of its resolved source RebarSet.
The HTML viewer shows the assembly name in the reinforcement element's properties.

Weld connections are resolved from active type-13 rows in table 32. The first endpoint is the weld
and the second is the part. Each resolved part is listed once in the weld's connected parts in row order.
The part lists the weld in its own weld collection. JSON carries both sets of identifiers.

`ModelWeld.StoredWelding` retains all saved attribute references. `StoredSeam1Attributes` and
`StoredSeam2Attributes` resolve the unique active seam rows in table 46. `StoredCommonAttributes` resolves
table 98, and `ReferenceText` reads the referenced string pool entry. Native JSON writes the saved IDs
and any resolved attributes. Scene properties show seam sizes, type codes and non-empty reference text.

`ModelWeld.ReferenceSegment` resolves supported type-40003 weld relationships through the two-point format in
table 43. It uses the weld origin in table 3 and the referenced axes in table 47 to return both endpoints in model
millimetres. Native JSON exposes the endpoints in `referenceSegment`.

`ModelWeld.SeamSegments` resolves the straight format of type-40001 relations in the
same tables. Table 43 stores X, Y and Z in separate blocks. In this format the second point is three
doubles after the first point within each block. The reader retains each span with its table 43
identifier and saved seam code. Native JSON includes
them in `seamSegments`. The scene draws the stored spans where available and uses the straight reference
when no spans are available.

When a seam uses a supported multi-point layout, `ModelWeld.SeamPath` preserves the ordered points in
model millimetres and the table 43 identifier. For the fields at body offsets 4, 8 and 12, `(0, 7, 1)`
stores three points in one row at slots 0, 3 and 6 of each axis block. The paired layouts share an
identifier and combine `(0, 10, 1)` with `(1, 3, 1)` or `(1, 6, 1)`.
Native JSON exposes the path in `seamPath`. The scene draws successive points, including the saved final point.

For supported two-part welds with no active seam or reference polygon relation, `ModelWeld.CoordinateSegment`
uses the saved coordinate-system origin as the midpoint and places the endpoints half the stored length in either
direction along the first axis. Native JSON writes these endpoints in `coordinateSegment`, and the scene draws
the span when it has no polygon-based weld geometry.

`ModelPourObject.RelatedObjectIds` lists the distinct saved identifiers in relationship row order.
The list can include generated reinforcement members without a corresponding `FindObject(id)` result.
When table 100 and table 135 reference each other's objects, `ModelPourObject.PourUnit`
and `ModelPourUnit.PourObject` resolve the pair. In that case the unit exposes the same saved
member identifiers as the pour object. Native JSON writes each collection when present and
includes the saved `pourUnitId` and `pourObjectId` links, including unresolved identifiers.

`ModelBolt.StoredPointList` follows the list ID stored in `BoltRow.PolygonId`.
Its points are in table 36 block order and use the stored coordinate frame.
`StoredPointList` is null when the bolt row has no positive list ID. A positive
ID with no active blocks has a null `Points` collection.
`ModelBolt.StoredAttributes` gives the saved standard, nominal diameter,
hole tolerance and point count when the bolt attribute ID resolves to a
unique active row. `RoundHoleDiameter` adds the stored tolerance to the
nominal bolt diameter.
`ModelBolt.HoleSettings` gives the five references at table 108 offsets
296 through 312 in file order, with the corresponding low five selection bits
from offset 12. Each reference resolves to the unique active table 152 row
when available. The settings describe the saved group options and their
X/Y allowances. They do not identify a particular penetration or rim.
`ModelBolt.HoleSpans` preserves the endpoints and the boundary record count from
table 142. `Penetrations` pairs the table 140 entries in hole-number order when
one span accounts for all the records and each pair has a matching part and
axial length. Each pair retains both original hole records and exposes the greater
Z endpoint first. Ascending pairs store the negative span on their lower record.
A part can occur in more than one pair. `FirstLocalPoint` and `SecondLocalPoint` give the boundaries
along the reference axis in the bolt group's stored local frame. They use X
and Y from the first table 36 point when both table 142 endpoints agree within
1e-8 mm, and Z from the table 140 offsets when their range matches table 142.
For a centered BPL slot, a validated final table 140 boundary on the same part can
extend beyond the last pair. `Holes` retains that record and `Penetrations` retains the
nominal face pair.
`BoltAttrRow.PenetrationSpan` and `PenetrationCenter` expose the stored span and
its center along local Z in table 108. `Field264`, `Field280` and `Field284`
expose the stored single-precision values, and `Field276` exposes the stored
signed integer. Each name gives the byte offset in the row body.

`ModelBolt.ResolveLocalFrame()` resolves the frame for supported planar positioning
when the reference penetration boundaries fit the faces of the available
straight-edged plates in exactly one orientation. When there are no such
plates in the reference penetration, it checks the opposite faces of the
available straight rectangular members using their decoded section sizes and
placements. When those references are unavailable, it checks straight portions
of the legs of the confirmed square-toed parametric angle. The frame uses the direction
between the stored bolt references for X and applies the saved X, Y and depth offsets
along the resolved local axes. The shifted reference passage must still agree with
the linked part faces.
`ModelBoltFrame.ToModelPoint(localPoint)` then maps a stored local point into
model coordinates.

`ModelBolt.ResolveLocalFrame(profileCatalog)` can also resolve a frame from the
flat faces of exact parallel-flange I-sections and equal-thickness angles in
the supplied catalog. A catalog entry used for a parametric angle must agree
with the stored leg dimensions. Supported fixed angles are placed from their
saved envelope centre and checked against their positioning record.
Other available linked-part references must agree with a new catalog-based frame.
If the face-normal candidates fail, the reader can derive the axis from the distance between
parallel material faces and the saved axial span. A single orientation must reproduce the saved
endpoints on every linked reference. Oblique plate passages require a convex prismatic contour.
When the nominal angle placement does not resolve the frame, the reader can use the width
coordinate of the saved K10 center. The center must be close to the profile envelope center,
and the resulting orientation must reproduce every linked reference, including catalog sections.
For a straight plate linked to a rectangular member, the reader can also derive candidate
orientations from the absolute positions of the saved boundary points. A candidate must
reproduce the complete intersections with both parts at the existing tolerance and select one orientation.

`ModelBolt.ResolvePlatePassages()` intersects each supported point's bolt axis
with the two faces of each straight-edged base plate confirmed by the reference
penetration. Each `ModelBoltPlatePassage` identifies the stored point index and
the plate and gives the two model-space intersections in descending local Z.
Axes outside or touching the contour are omitted. The result describes the
base plate geometry before any cuts and gives no hole diameter.

`ModelBolt.ResolveBasePassages()` also intersects the saved bolt axes with
supported straight rectangular and parametric angle members confirmed by the
reference penetration. Angle passages follow the circular root profile.
A `ModelBoltBasePassage` gives the point index, linked part and endpoints in
descending local Z. Separate segments through a single part have the same
point index. Member geometry is in model millimetres, before cuts and end fittings.

`ModelBolt.ResolveBasePassages(profileCatalog)` includes confirmed I-sections
and catalog angles. It preserves gaps between the flanges and includes the
circular root and toe curves of its catalog angles. The scene adapter gets the
same positioned I-section geometry from `ModelPart.ResolveISectionMemberGeometry(profileCatalog)`.
Passages resolved using a K10 angle center use that same anchored placement for their endpoints.

`ModelBolt.ResolveSplitPlatePassages()` handles a supported curved plate with a finite rectangular
cut that divides the stored bolt passage, together with its linked straight plate. It returns
material intervals only when both mirrored frames match all three stored reference passages
and the modeled bolt point gives the same world-space intervals in both frames. The endpoints
are ordered along the split plate normal.

`ModelBolt.ResolvePassages(profileCatalog)` returns the confirmed base passages
when available and otherwise uses the split-plate layout. Each segment carries
its bolt pattern point index, linked part, endpoints in model millimetres and
source. The endpoints and segment order follow the selected geometry method.

`ModelBolt.ResolveHoleGeometry(profileCatalog)` returns the same passages and
the available `ModelBoltRoundHoleRim` values. `RoundHoleRims` describes the
first endpoints and `RoundHoleExitRims` describes the second endpoints.
`ModelBoltRoundHoleRim.Center` gives the corresponding endpoint in model
millimetres. The two radial vectors lie in its planar face
and use the stored round hole diameter, including tolerance. This includes
legacy oversized groups where every table 140 boundary carries the same
oversized tag (direction 0, type 1, shortening 0). An oblique bore
produces an ellipse. For base passages the rim uses the face before cuts. For
split-plate passages it uses the confirmed stock, cutter or adjacent plate face
at the ordered endpoint. Rims are not clipped against face boundaries. Unsupported
boundary tags and ambiguous faces retain their confirmed passages and omit rims
at unsupported endpoints. The table 140 boundary words alone cannot distinguish
every slotted hole from a round one. The first table 140 pair for each distinct
part, in hole-number order, identifies its table 152 setting. A selected setting
can identify a centered slot with a positive X or Y allowance. `SlotRims` and
`SlotExitRims` carry the projected circular radius vectors and the half extension
along the slot. The scene adapter uses paired rims to cut the slot into supported
parts. Settings with simultaneous X and Y allowances or unrecognized offset
words retain their passages without a slot rim.
`ModelBoltPassageSource.BentPlateCrease` identifies a bolt axis that intersects the
outer leg face and meets the nominal inner leg plane within the fold. These
boundaries are available through `ResolveHoleGeometry()`. When a saved additional
boundary extends the cut beyond the second endpoint, `ModelBoltSlotRim.ExtendedCutEnd`
gives that cutter endpoint in model millimetres.
`ModelBoltPassageSource.ISectionWebFillet` uses confirmed nominal web planes as cutter bounds
when the bolt bore overlaps the web-to-flange fillet. A centered slot with a verified flange
pair is placed on the flange identified by that pair.
`ModelBoltPassageSource.ISectionFlangeWidth` describes the centered slot cutter
across both nominal width faces where a verified interval, or two side intervals
separated by the nominal web, lies at the flange-to-web junction.

`ModelPart.ResolveAngleMemberGeometry()` gives the positioned outside-corner
line and the section axes of a supported straight angle in model millimetres.
`ModelPart.ResolveAngleProfileGeometry(profileCatalog)` also gives the root and
toe arcs in millimetres measured from the outside corner along both legs.
A catalog definition must match the exact profile name. Parametric parts also
require matching dimensions. Fixed angles use the dimensions from the catalog.
Their saved envelope center and length determine the placed corners when each local placement
coordinate agrees within the 0.001 mm offset precision and single-precision storage rounding. The placed
end can extend past its corresponding reference point.
Supported square-toed profiles have zero toe arc radii.

`DrawingDocument.ReadBoltPatternProjections(snapshot, model)` joins drawing
objects to bolt groups by view and GUID. For a face-on snapshot view, it
returns the saved circle or arc centers when all of them match the modeled
point pattern. If needed, it checks the X and Y shifts stored at offsets 4
and 32 in table 119 for supported positioning records. Each result supplies
the view-relative position and its model-space projection on the view plane.
`DrawnDiameter` gives the diameter in model millimetres when the saved curves
at that center agree. The view plane does not specify depth along the bolt axis.

`BoltAssemblyCatalog.Read(path/stream)` reads the `BoltAssemblies` and `Bolts`
arrays of an explicitly supplied JSON `.bass` export. `FindScrews(attributes)`
matches the model's stored standard to a unique assembly, follows its screw
standard, and returns every screw of the stored diameter in catalog order.
`FindScrewAtStoredLength(attributes)` returns a unique screw whose length
matches `Field280` at the model's single-precision storage resolution. An
unknown or ambiguous standard or length yields null.
The catalog retains the element dimensions, type codes and six numeric
parameters, and the assembly's nut and washer standard references.

`TdbFile.Open` opens uncompressed version 3 `screwdb.db` and `assdb.db`
as `BoltCatalogDocument` and `BoltAssemblyCatalogDocument`. The component
document returns the stored dimensions in millimetres, weight, type code
and six numeric parameters. These are the single-precision values from
the binary file, widened to the API's double-precision element fields.
Use `FindAssembly(standard)` to resolve the model's stored assembly name,
then pass the result's `ScrewStandard` and the model diameter to
`BoltCatalogDocument.FindScrews`. The documents retain their original
bytes in `Payload` and support `ToJson`, `WriteJson` and CLI `info` and `export`.

`ModelPart.StoredPositioning` and `ModelBolt.StoredPositioning` return the
unique active table 119 record for the saved positioning ID, when available.
The properties give the stored values. Bolt placement in model coordinates
requires a separate interpretation of these values.

`ModelReinforcement.ReferencePath` stores the reference vertices in model millimetres, in their original order.
For a group, the path describes the stored reference even when the group contains several bars.
`Grade` and `Size` resolve the stored catalog labels for single bars and groups. `IsStraightBar`
identifies a supported single-bar record with a two-point path, neutral placement and no hooks.
Native JSON exposes those fields as `grade`, `size` and `isStraightBar` when available.
`BendRadii` contains the stored internal bend radii in millimetres and in file order.
`Hooks` exposes the two stored hook entries in file order, including all-zero entries.
Each `ReinforcementHook` gives `AngleDegrees`, `InnerRadius` and `StraightLength`. Both lengths
are in millimetres. Native JSON uses `bendRadii` and `hooks` with those values when available.
These are shaping inputs for the stored reference path.
`GetBentPath(actualDiameter)` reconstructs the centerline of supported bars with one
plain bend, a hook-free U shape, or a U shape with two identical outward semicircular hooks.
For supported single-bend or hook-free U-shaped groups, it reconstructs the reference centerline. Apply the translations from
`GroupPlacement` to that centerline for the individual bars. Supply the actual diameter in millimetres.
`ModelReinforcementPath` gives the ordered segment endpoints and circular segments in model
coordinates. Each `ModelReinforcementArc` gives the center, centerline radius, unit normal and
positive sweep angle. Unsupported configurations return `null`.
`ModelReinforcement.ResolveBarGeometry(catalog)` combines the catalog's actual
diameter with the supported straight or bent centerline and any group translations.
The path, diameter and translations use model millimetres.
`ModelReinforcement.Distribution` and its JSON counterpart `distribution` expose the stored group spacing
mode, spacing values and local placement points. For code 2, `RequestedBarCount` reads the
positive integral value in the spacing list or the count stored directly in the supported definition layout. The placement list keeps the original order and zero entries. It describes the
stored inputs for a group before distribution of the individual bars.
For supported exact-spacing groups, `ModelReinforcement.ExactSpacingOffsets` and
`exactSpacingOffsets` in JSON give one translation per bar, in model millimetres, from the
stored reference path. These translations apply to the full reference path.
The reader accumulates the explicit gaps from the first station, which can be shifted from the
reference path when the two matching axial placement values are present.
`ModelReinforcement.GroupPlacement` provides a common API for supported straight and bent
groups. `BarCount`, `LastOffset` and `GetOffset(index)` give the number of bars and placement
relative to the reference path in model millimetres. Bent groups with a supported uniform
layout expose `barCount` and `lastOffset` as `groupPlacement` in JSON.
For supported straight groups, `ModelReinforcement.StraightGroup` and its `straightGroup`
JSON counterpart give the bar count and the translation of the last bar from `ReferencePath`.
`GetOffset(index)` returns the translation of the indexed bar in model millimetres.
In the supported centered two-bar layout, the path is between the bars. The JSON
`straightGroup` gives both `firstOffset` and `lastOffset` from that path.
In addition to supported groups with exact intervals, supported layouts include straight,
single-bend and hook-free two-bend groups with an explicit count. The stored placement
vector can translate unspliced groups obliquely. For supported straight groups
without splices, target spacing divides the full translation between the stored end positions
into equal intervals. A remainder of at least one tenth of the target adds an interval. The
stored scalar list bounds the interval count, and a short span can yield a single bar.
For supported single-bend groups with cover, the native reader offsets the legs and tips
using the stored cover values. Target spacing uses the inset span. Explicit intervals
accumulate from the first inset station. A supported straight layout with the first
station excluded starts at the first saved interval and keeps the following intervals.
Supported single bent bars also apply the stored cover to the legs, ends and reference plane.
For the supported U-shaped bars and covered stirrups with two flexible end spaces
(code 6), the placement gives the centred, fixed-spacing interior stations and any
included outer stations. The native bend path uses the saved concrete cover, separates
the 90-degree hooks of rectangular stirrups and reconstructs the tangent arcs of the
supported overlapping 135-degree hooks for 10 mm bars.
Supported closed rectangular stirrups with explicit intervals (code 1) use the saved
offsets and reconstruct 90-degree hooks with or without cover and 135-degree hooks
for the layout without cover.
For supported six- and eight-vertex bars with explicit intervals, the stored placement
vector gives the direction of the intervals and the side inset. The stored starting
elevation shifts the path along the local Z axis. The bend path also separates
overlapping terminal segments of the supported hook-free bars.
Use `GetOffset(index)` for each bar. For flexible groups and covered single-bend groups,
the `groupPlacement` JSON adds `firstOffset`,
`firstInteriorOffset` when there are interior bars, and `interiorStep` when there are at
least two interior bars. All offsets are relative to the stored reference path in model millimetres.
The native JSON adds a `reinforcements` array for models with reinforcement objects and writes available paths as `referencePath`.
For a bar, group or mesh with a linked attribute row, `ModelReinforcement.Class` and the JSON `class` property expose the
stored class from byte 8 of table 54. For a RebarSet they expose the default class from byte 4 of table 114,
including when its linked definition uses an unsupported geometry layout.
Generated groups inherit that class when every linked modifier is identified as an end detail or splitter.
The scene adapter uses the resolved class to color supported reinforcement geometry.
It stores the serial number, start number and prefix from the linked numbering entry as separate fields,
along with the host identifier when present. The model's parent identifier remains a separate relationship.

For supported bent reinforcement meshes, `ModelReinforcement.MeshDefinition` and the native
`meshDefinition` JSON provide the stored dimensions, size labels, pitches and initial stations.
`ResolveMeshGeometry(catalog)` resolves the two actual diameters and the physical paths in
model millimetres. The bent cross bars share a profile with circular bends and a series of
translations. Straight longitudinal bars can be read by index along the developed profile.

`TeklaModel.ReinforcementSplices` lists type-74, subtype-0 objects. Each splice retains its
identity and exposes the unique active table 78 record through `StoredSplice`. The record
stores both operand IDs in order, the splice type code and the lap length in millimetres.
`FirstReinforcement` and `SecondReinforcement` resolve those operands when present.
`ModelReinforcement.Splices` links back to the same instances. Native JSON includes
`reinforcementSplices` for models with such objects, including stored operand IDs that could
not be resolved in the model.

`ModelReinforcement.ResolveVariableBarGeometry(catalog)` returns the actual diameter,
bar count and individual axes in model millimetres for the supported straight
variable-length layout. It interpolates between two stored endpoint pairs, accounting
for supported chains of centred laps. It requires an exact grade and size match and
returns null for ambiguous counts, unsupported splices or plane operations.
`TdbIO.Scene` builds one cylinder per resolved axis.
For supported straight groups of constant length, `ResolveBarGeometry(catalog)` applies
the same splice adjustments and returns the adjusted reference axis and its translations.
Supported splice chains can include straight groups of both layouts. The stored
`ReferencePath` still contains the original coordinates.

`ModelReinforcement.StoredSubtype9Definition` exposes the stored definition for supported
type-47, subtype-9 objects. Its table 114 attributes expose `Name`, `Grade`, `Size` and
`BendingRadius` (inner radius in millimetres). Native JSON includes these fields and the model
also exposes the grade and size on `ModelReinforcement`. The original offset-based field names
are still available. The definition follows the two table 102 chains in stored order to the table 115
and 117 elements. Each element exposes its referenced table 36 points in their stored coordinate frame.
Each table 117 element can also expose `StoredSettings`. It gives the table 150 link,
the referenced table 51 settings identifiers and raw fields at bytes 20 and 24, and the
table 52 scalars in their original order, including zero entries and linked continuation blocks.
`StoredFrame` exposes the object's origin from table 3 and its normalized axes from table 47.
`StoredFrame.Value.ToModelPoint(point)` applies this frame to an explicitly supplied local point.
Element point lists still expose the coordinates as stored.
`ResolveContourSection(fraction)` intersects the stored table 115 contours with a plane
perpendicular to a single straight table 117 guide. The fraction runs from the first guide
point to the last. Supported contours are planar convex quadrilaterals with straight edges.
The resulting segments use stored coordinates. They describe sections through the saved
contours before cover, bends or bar distribution.

`ModelReinforcement.StoredBarOffsets` exposes the saved leg depth, start and end offsets
in millimetres. In the supported 36-byte table 113 layout, byte 24 links to a single
table 52 block with three scalars in that order. Each unset value is exposed as null.
Native JSON writes the available values in `storedBarOffsets` as `atDepth`, `start`
and `end`. These inputs are available independently of geometry support.

`ModelReinforcement.StoredSubtype9Associations` exposes the active table 145 row
for a subtype-9 reinforcement. The table 102 lists of related set identifiers and
part identifiers preserve stored order, including identifiers without a resolved object.
`RelatedRebarSets` and `AssociatedRebarSetParts` expose the resolved objects in that order.
A RebarSet part association can include several concrete parts around its generated bars.
Native JSON writes both identifier lists in `storedSubtype9Associations` when a table 145 row
is available. An empty array represents an absent list in that row.

`ModelReinforcement.LegSurfaceIds` and `ModifierIds` preserve the active
RebarSet relationship targets in table 16 order. Use `TeklaModel.FindRebarLegSurface(id)`
to resolve a type-97, subtype-1 surface from `TeklaModel.RebarLegSurfaces`.
The surface exposes the parent part ID, layer number and selector ID from table 124.
`StoredPick` gives the parent-local point and normal from table 126, and
`ResolveModelPick()` transforms them into model coordinates when the parent frame is
available. The resulting point and normal identify a picked face plane. The surface
polygon depends on the parent solid. Native JSON includes `rebarLegSurfaces` when present
and the `legSurfaceIds` and `modifierIds` arrays on linked reinforcement objects.

For a straight rectangular parent, `ResolvePlanarContour(profileCatalog)` returns the
picked face after supported end fittings and solid cuts. It gives the outer boundary,
inner loops and outward normal in model coordinates. It supports convex straight-edged
cutting prisms and transverse sections through plate-shaped cutters with straight or
circular edges. Supply the profile catalog when a numeric cutter profile is ambiguous.

`ResolveContours(profileCatalog)` gives the same planar contour as one entry or
returns the ordered facets of a supported curved side of a horizontal rectangular
polybeam. For a curved side, the saved pick must identify a unique chord subdivision
of the stored arc. The method resolves the connected facets after the supported cuts
and returns an empty list when it cannot resolve that surface.

`ModelGeneratedReinforcementGroup.ResolveLegSurfaceBarGeometry(reinforcementCatalog, profileCatalog)`
resolves vertical axes on a supported planar leg surface without modifiers. It uses the
stored spacing and group bounds for the stations and sections the resolved wall contour
for the elevations. The upper and lower end insets are relative to the contour and come
from the stored group elevations. The result exposes the individual axes in `CutAxes`.
`TdbIO.Scene` uses the result to add one bar per resolved axis.
For a supported curved wall, `ResolveCurvedLegSurfaceBarGeometry(reinforcementCatalog, profileCatalog)`
measures stations along the outer chord guide. It projects each station onto the
inner side before applying the insets and assigns the axes to the paired groups
using their stored bounds.

`ResolveSplitLegSurfaceBarGeometry(reinforcementCatalog, profileCatalog)`
resolves a shared straight axis and vertical translations for a supported group
between an upper wall step and an end face with two splitters. The reader checks
both wall contours and the splitter lines against the guide and saved group
extent. Supply the profile catalog when the wall step uses a numeric cutter.

`ResolveSplitCurvedLegSurfaceBarGeometry(reinforcementCatalog, profileCatalog)`
resolves a circular axis and vertical translations on a supported curved
wall. The axis radius comes from the swept wall and the layer clearance.
Its endpoints are the opposing corners of the saved group extent, checked
against the side contour, the end fitting and a staggered splitter.

`ResolveStaggeredLegSurfaceBarGeometry(reinforcementCatalog, profileCatalog)`
resolves translated straight axes on a supported wall joined to two curved
leg surfaces with staggered splitters. Both wall sections and the curved
facets must stay constant across the group's vertical clearance band. The
saved extent supplies the split-side end and the stations use twice the guide pitch.

`ResolveJoinedSplitLegSurfaceBarGeometry(reinforcementCatalog, profileCatalog)`
resolves individual centerlines where a straight leg joins a circular leg at a
wall fitting. The straight leg ends at a supported end face or a sloped polygonal
cut with cover applied to the bar axis. Supply the profile catalog when a numeric
cutter profile must be resolved.

`ResolveLappedSplitLegSurfaceBarGeometry(reinforcementCatalog, profileCatalog)`
resolves the long circular bars with a straight leg on the near side of a
staggered lap. The saved extent and the direction at the wall end determine
the distance from the joint to the end of the lap.
The cut or end face determines the direction at each station. A single bar
clipped before the lap is resolved from the cut.

`ResolveCutStaggeredLegSurfaceBarGeometry(reinforcementCatalog, profileCatalog)`
resolves straight axes on the far side of the corresponding staggered lap.
The reader subtracts the stored lap length from the connected bar's leg
length and uses the sloped cut to find the opposite endpoint for each station.

`ResolveSplitEndLoopGeometry(reinforcementCatalog, profileCatalog)`
resolves U-shaped axes at a supported split end face. The two neighboring
straight groups identify the spacing phase change. Each leg projects its
lap length on the corresponding side direction below the curved wall cutoff.

`ResolveCurvedHookedStirrupGeometry(reinforcementCatalog, profileCatalog)`
sections supported circular layouts through the picked inner and outer facets.
Each contour receives its face-normal cover and two end hooks. The method
returns the supported paths in guide order, including the final station on
the closing facet. The closing hook at the transition to the straight
continuation uses the radial construction as an approximation.

`ResolveFacetedGuideBarGeometry(reinforcementCatalog)` sections stored table 115
leg faces at radial stations along a circular table 117 guide. It resolves
supported U-shaped paths with layer-dependent side cover and a shared bridge
elevation, or a straight end bar at the first inset. The result includes the
bend arcs in model millimetres. The reconstructed group extent must match the
saved bounds. `TdbIO.Scene` consumes the individual paths in guide order.

`ResolveCurvedLegFaceBarGeometry(reinforcementCatalog)` handles a supported
layer-2 leg face and three straight table 117 guides. Each bar follows the
circle through its three inset guide points. The reader uses the saved axis
height for the cover, trims the arc at the end edges, and checks the end points
against the saved group extent. The result retains one circular arc per bar.

`TeklaModel.FindRebarModifier(id)` resolves end detail modifiers (type 96,
subtype 1) and splitters (subtype 3) from `TeklaModel.RebarModifiers`.
`StoredPoints` follows the saved table 36 reference, and `StoredFrame` uses the
modifier's own origin and axes. For straight two-point paths, `ModelLine`
gives the endpoints in stored order in model millimetres. Native JSON exposes
the references and resolved lines under `rebarModifiers`.
For an end detail modifier, `EndDetailHookSettingsId` preserves the table 52
reference from table 120. `StoredEndDetailHookSettings` exposes the stored
hook angle, inner bend radius, straight length and the raw scalar at byte 48
of the value block. Individual values
can be unset. Native JSON includes the reference as `endDetailHookSettingsId`
and the resolved values as `endDetailHookSettings`.
`ResolveHookedStirrupGeometry(reinforcementCatalog, profileCatalog)` on a
generated group restores a rectangular stirrup with supported 135° end
hooks. It requires four stored leg faces across the group, an end detail
modifier along the selected straight guide segment, and matching saved
bounds. For an oblique guide, the reader resolves the rectangular body dimensions
from the saved bounds in the source frame. The result gives one path with the overlap bends and the translations
of all bars. The scene uses this path through the public API.
For a splitter, `SplitterSettingsId` preserves the settings reference from table 122.
`StoredSplitterSettings` reads the lap length, lap side, stagger mode and stagger distance
from the linked table 121 row. Native JSON includes these as `splitterSettingsId` and
`splitterSettings` when available.

`TeklaModel.GeneratedReinforcementGroups` exposes the active type-10247, subtype-0
objects. `FindGeneratedReinforcementGroup(id)` and `FindObject(id)` return the same
group. Its `Source` is the subtype-9 reinforcement linked by a unique active table 16
relationship of type 60005. `ModelReinforcement.GeneratedGroups` lists the groups
linked to that source. Groups without a resolved source remain available on the model.
`Members` follows active table 16 relationships of type 60003 in file order. It
exposes the referenced identifiers, with GUIDs from table 131 and numbering from
tables 105 and 96 where available. Use `FindGeneratedReinforcementMember(id/guid)`
to look up a member across the model. A GUID shared by multiple member identifiers is
ambiguous. `StoredPourObjectId` gives the destination when active type-99 relationships agree.
Zero means the member is explicitly unassigned. A missing value means the assignment is
missing or ambiguous. Resolve a positive value with `FindPourObject(id)`, then follow
`ModelPourObject.PourUnit` when available. Native JSON includes `generatedReinforcementGroups`
with members and the same saved assignment values. `StoredBounds` exposes the saved minimum and maximum
triples linked from table 136 to table 52. For a resolved source the triples use its
local coordinate frame. These bounds describe the saved group extent.

`TeklaModel.ResolveGeneratedReinforcementGeometry(catalog, modelOptions, profileCatalog)`
resolves supported geometry across the model in millimetres. Each result names its
source group and contains a straight layout, a shared path, individual axes or
individual paths. Basic straight layouts are returned first. Unsupported layouts
yield no result. The method uses the same readers as the following group methods.

`ResolveStraightAxes()` reconstructs the axes of supported groups on a single
rectangular contour with a straight guide. The group's saved bounds and member
count constrain the spacing and the last axis. The final interval can be
shorter than the regular intervals. The result gives a reference centerline
and translations in model millimetres. The same calculation supports the
extended RebarSet record with a single rectangular leg face, a straight guide
and no additional leg face offset, attached leg surfaces or modifiers. The
saved bounds already include the bar offsets. Both full and shortened intervals
describe axes only. If an active source cut intersects the saved axis extent,
the group is left unresolved.
`ResolvePlaneCutAxes(modelOptions, actualDiameter)` handles a single supported
source plane cut at the lower end. Pass the matching model's `EnvModelOptions`
document and the actual bar diameter in millimetres. The calculation uses the
first stored side cover, straight-bar rounding step and tolerance for rounding
mode code 1. It projects the circular bar radius onto the cut normal and
rounds the resulting length down. The result gives each axis in model
millimetres and preserves the saved group bounds.
`ModelGeneratedReinforcementGroup.ResolveBarGeometry(catalog, modelOptions)`
combines the supported straight axes with a unique actual diameter from the
exact grade and size stored in table 114. The model options are required to
resolve a supported plane cut.
`ResolveBentBarGeometry(catalog)` returns the common centerline and translations
for supported open U-shaped groups on a straight guide. The reader uses the stored
leg-face sections and group bounds to resolve the open ends, the web and any
inclination across the group. The catalog diameter contributes to the bend radius.
`ResolveLegFaceBarGeometry(catalog)` resolves supported straight and single-bend
profiles on leg faces with a stored bar count. It also resolves supported chains
of offset leg faces with a common sweep direction. The result provides the centerline
and translations of the bars in model millimetres.

For parts, `PositionNumber` and the JSON field `positionNumber` expose the stored `FPos`.
When the series start and `FPos` are positive, `FabricationPositionNumber` and
the JSON field `fabricationPositionNumber` contain `StartNumber + FPos - 1`.
The native JSON, scene and IFC use this number in the part mark. If it is unavailable, the mark uses the stored position.

Use `ModelPart.LocalFrame` for the part's stored coordinate frame. It resolves the direction ID
in table 10 against active rows of table 47. Native JSON includes `localFrame` with the origin,
axis-row ID and both vectors when it resolves. `CoordinateSystem` and `coordinateSystem` retain
the legacy lookup in table 3.

`ModelPart.StoredGeometry` exposes the active root node linked from table 10, with its point list
when the node kind and link resolve. Blocks with the same list ID are assembled by their
zero-based block index through the final end marker. Native JSON includes the root ID, kind code,
and the linked point list ID or raw field at offset 16. Resolved points appear in sequence order
with their XYZ values, codes and four raw parameters. `GeometryListPoint.CornerRadius` and the
JSON field `cornerRadius` give the stored radius in millimetres for codes 20 and 30.

`ModelPart.CenteredPlateGeometry` reconstructs the two boundary contours of a base plate in
model millimetres. It requires a part of stored type 2 and subtype 1, a
thickness-only `PL` profile, a supported active positioning record in table 119, and an
planar contour from node kind 1. The contour already lies on the positioned midplane for the
supported depth settings. The reader supports stored depth codes 0 and 1 with zero offset, and
code 2 with a finite offset, when the other positioning fields are zero. Form-2 `PL` plates support
finite signed offsets in code 0 for untrimmed corners and in code 1 for untrimmed or symmetric line-chamfered
corners. The K10 origin must lie along the plate normal from the K13 reference point at the saved
offset for code 0, or half the thickness plus that offset for code 1.
For a straight four-corner form-2 `PL` contour with plane code 1 and depth code 2, both K13
reference points must match the first edge of the positive face at the stored K10 placement.
All additional positioning offsets must be zero.
Plain corners contribute
one vertex. A supported line chamfer (code 10) contributes two vertices in boundary order. The
line chamfer requires equal positive distances along the adjacent edges and zero height parameters.
For convex four-corner form-2 `PL` contours with depth code 2, a single chamfer may run past one adjacent
side when it creates a single crossing and the K10 placement matches the K13 reference. The two face
contours preserve the extended chamfer. `ChamferCrossing`, also available as `chamferCrossing` in JSON,
identifies the other edge and the crossing's fractional position along the first edge. Scene export splits the
cap into two loops and retains their relative winding for plates with no further cutting operations.
The reconstructed midplane projects local
Z residuals of magnitude at most 0.00000001 mm to zero. For an unshifted form-2 `PL` contour
with untrimmed corners and an orthonormal frame, the tolerance is 0.0001 mm when both K13
reference points confirm the projected first edge on the midplane. The raw coordinates remain available in
`StoredGeometry`. The `centeredPlateGeometry` JSON object contains the thickness, unit normal and
both face contours. `ModelPlateGeometry.Arcs` describes circular edges shared by both contours
and appears as `arcs` in JSON when present. A code 20 corner is a tangent rounding. Code 30
uses the saved corner as its circle center. These codes require a positive radius in the first
parameter, zero for the other three, and an orthonormal stored plane frame. An arc's
`startVertexIndex` links to a vertex of each face boundary and its end is the following vertex.
Two adjacent tangent rounds can share a vertex when their trims meet within the precision of the stored radii.
`center` is in the midplane in model millimetres. Offset it by half the thickness along or
against `normal` for the two face centers. `radius` is in millimetres and the sign of
`sweepRadians` follows the right-hand rule around `normal`. The contours describe the
base plate before other model operations.

`ModelPart.GetCenteredPlateGeometry(catalog)` also resolves supported numeric slab and plate tool profiles using
the supplied model catalog. If that catalog has no exact entry or fixed definition with the same name,
the number gives the thickness in millimetres. Scene and HTML export use the same lookup.
For a straight-edged form-82 slab with depth code 2 and zero offset, the reader projects local Z
residuals up to 0.0000001 mm when the K13 reference point confirms the positive face at half a
thickness from K10. The slab's stored point coordinates remain available in `StoredGeometry`.
A numeric form-2 contour tool with plane code 1 and depth code 2 uses the saved midplane when
both K13 reference points match the first edge of its positive face. Horizontal contour slabs
can subtract these tools at their stored depth.

`ProfileCatalogDocument.TryGetOutline` resolves a supported fixed profile by exact name from
the supplied version-10 catalogue. `ProfileCatalogOutline.Boundary` gives the stored outer points,
and `OuterCircle` gives the circle when two verified semicircles define the outer loop. Both
representations support circular holes. All coordinates and dimensions are in catalogue millimetres.
When separate width and height properties are unavailable, the outline extents provide its dimensions.
`ModelPart.GetCatalogOutline` checks the height and depth offsets of a straight form-60 `P` profile
against K10 and K13. A named straight form-10 profile with centered positioning requires the
K10 origin and K13 start point to coincide.
`ModelPart.ResolveCatalogOutlineMemberGeometry(catalog)` also checks the reference axis and returns
the two section origins in model millimetres and the unit directions of extrusion and positive
catalogue X and Y. The scene adapter uses 36 segments for each circular boundary and applies
supported cuts and fittings. `TdbSceneResult.CatalogOutlineCount` counts parts exported using
these outlines.

`ModelParametricProfile.TryParse(name, out profile)` builds the cross section of a supported parametric
profile from its name. The name is the prefix followed by the dimensions in millimetres; whitespace after the
prefix is ignored, the decimal separator is a point, and the separators are those of the form below.

| Family | Name forms | Dimensions |
| --- | --- | --- |
| `WeldedI` | `HIh-s-t*b`, `HIh-s-t1*b1-t2*b2` | height, web thickness, flange thickness and width; the first flange is the top flange |
| `T` | `Th-s-t-b` | height, stem thickness, flange thickness, flange width; the flange is at the top |
| `Z` | `Zh*b*t` | height, full width between the outer flange tips, wall thickness |
| `C` | `Ch*b*t` | height, flange width, wall thickness |

`Values` keeps the dimensions in name order, `Dimensions` gives the envelope height and width, and
`Outline` gives a polygon without holes, centred on the envelope. Section Y points to the top of the section.
C flanges open toward positive section X; the Z bottom flange runs toward positive X and the top flange toward
negative X. Corners are sharp: the outlines have no root radii or bend radii. The name forms and section dimensions
follow the diagrams in the Tekla Structures help page on predefined parametric profiles. Placement and orientation
in model coordinates still need comparison with a native Tekla export. Tapered `HI` forms, `HK`, `HQ`, `CC`,
`CW` and the other parametric families are not supported.

`ModelPart.ParametricProfile` holds the parsed profile of a straight form part (type 2, subtype 0) when the stored
profile prefix is one of these prefixes and the stored parameters form a supported name. A name stored without a
separate prefix is a catalogue name and is not parsed. `ModelPart.ResolveParametricProfileMemberGeometry()` returns
the outline and its extrusion frame in a `ModelCatalogOutlineMemberGeometry`. It uses the plane and depth codes and
offsets of the positioning record, as for a rectangular section of the envelope size, and requires zero axial
offsets and a K10 origin within 0.001 mm of the resulting envelope centre. The scene adapter extrudes the outline,
applies supported cuts and fittings and counts the parts in `TdbSceneResult.ParametricProfileCount`. The IFC
exporter writes the outline extrusion as a faceted BREP instead of the proxy box; it applies no cuts or fittings.
Other parts keep their proxy geometry.

A straight part with a supported parametric `D` or `PD` section exposes
`ModelPart.RoundSection` and the JSON object `roundSection`. The outside and inside
diameters are in millimetres. The inner diameter is zero for a solid round section.
For a solid form-50 `D` section with a signed shift in centered depth mode, `ModelPart.RoundSectionDepthOffset`
and `roundSection.depthOffset` expose the offset along local Z in millimetres when the K10 origin confirms it.
`ModelPart.ResolveRoundMemberGeometry(profileCatalog)` returns the placed center of each end face,
the section diameters in millimetres and the unit axes used by the scene adapter. It uses the saved
section first and can resolve an exact circular hollow section from the supplied catalog.
`ModelPart.ResolveFittedRoundMemberGeometry(profileCatalog)` also resolves the centers, outward
normals, and transverse directions on both end planes when a fitting changes the stock.
The same directions map the inner and outer boundaries of a hollow section. The minimum
remaining axial length is checked over the entire outside circumference before tessellation.
If no fitting is applicable, the original method still returns the placed stock.

`ModelPartGeometryOperation.ResolveRoundCutGeometry()` resolves solid form-0 `D` cutters
with default positioning when the saved coordinates confirm the frame. It returns the
diameter and both placed end centers in model millimetres. The scene subtracts a finite
24-sided prism so material outside the saved tool depth is preserved.

`ModelPartGeometryOperation.ResolveRoundPolybeamCutGeometry()` resolves the
filled outer sweep of a supported hollow round polybeam used as a cutting
operand. The native result provides its straight legs, circular centerline,
outer diameter and the operand's plane cuts in stored order. The tool retains
the negative half-space of each plane. The scene applies supported round sweep
cuts with two tangent legs and a plane trim across the outgoing leg. It rebuilds
the planar surface around each confirmed opening and adds the channel walls or a
blind end. The sampled cross-section uses sixteen sides. The cut requires at
least one planar opening and a sweep clear of the remaining host surfaces.

`TeklaModel.ResolveRoundExtensions()` identifies supported narrower, solid round operands on the same
axis at the end of a round host. Results are keyed by host part identifier and provide the operand
identifier, section axes, face centers and radii in model units. Both records remain available in
the model and native JSON.

A supported `PHI` profile with equal flanges exposes `ModelPart.TaperedISection` and
the `taperedISection` object in native JSON. This includes the heights at the two reference
points, web and flange sizes, and the lower flange offset along local Y, all in millimetres.
The lower flange runs parallel to the reference axis and the top flange thickness is measured
perpendicular to the sloping surface.
`ModelPart.ResolveTaperedISectionGeometry()` returns the two base contours with corresponding
vertices in model millimetres. `ModelPart.ResolveFittedTaperedISectionGeometry()` intersects the
corresponding longitudinal edges with the assigned fitting planes and returns both end contours
and their outward normals. A missing or unassigned end fitting keeps that end's base contour.
The method returns null for an unresolved axis or a midpoint fitting with no clear assignment.
It also returns null if an edge cannot reach its fitting plane in the forward direction or if the
fitted ends cross, touch, or leave less than 0.001 mm of axial length at a vertex. The scene adapter
triangulates the resulting contours.

`ModelPart.PolybeamPath` and native JSON `polybeamPath` expose ordered model-space path vertices in
millimetres and one circular edge for supported polybeams and polybeam cut operands. The path resolves
a tangent round or an arc through three stored points. For a tangent round, the second stored parameter
can be zero or repeat the positive radius in the first parameter. The third and fourth parameters must be
zero. The arc identifies its first vertex and carries its center, unit normal, radius and sweep in radians. `ModelPart.RoundSection` also carries the outer
and inner diameters of supported centered hollow round polybeams.
For a centered form-4 rectangular polybeam with two tangent legs, `RectangularSection` gives the
height perpendicular to the bend plane and the width along its radial direction. This requires
the K10 origin to agree with the first path point and its saved axes to agree with the path tangent
and bend plane. The scene sweeps the rectangle along the legs and the circular bend and applies
supported plane cuts to the resulting solid.

`ModelPart.FlaredFootingGeometry` and native JSON `flaredFootingGeometry` expose the axis and ordered end contours
of a supported straight form-30 PCTRI footing in model millimetres. Its four parameters give the total width,
total height, distance of the flare start from the wide base, and the inset on each side of the narrow end.
The contours use the stored K10 frame. The reader confirms its alignment with the K13 references and centered
K119 placement with a signed plane offset before placing the stock. The scene adapter sweeps the section and
applies supported operations.

`ModelPart.AngleSection` exposes the nominal height, width and common leg thickness in millimetres
for supported straight L profiles. `ModelPart.AngleSectionPlacement` gives the signed axial offsets
at the start and end along X and the outside corner offset along local Y and Z. Native JSON uses
the optional `angleSection` and `angleSectionPlacement` objects.

`ModelPart.RectangularSection` exposes the dimensions of a straight or swept rectangular section in millimetres.
For straight PL sections the larger dimension is along local Y and the smaller one is along local Z.
Straight form-0 and form-10 PL parts accept both `*` and `X` separators. Centered PL placement with zero offsets
requires the K10 origin to agree with the K13 start. Form-30 PL pile caps use the `*` separator and centered
plane and depth modes. They can carry a signed plane offset when K10 confirms the resulting section center.
In supported straight numeric profiles the first dimension is along local Y and the second along local Z.
Square form-40 strip footings with `X` use plane code 2 with zero plane offset and the saved depth offset.
The computed section center must agree with the K10 origin.
`ModelPart.RectangularSectionPlacement` gives the center offsets along Y and Z and the signed end
offsets along X for supported positioning.
Native JSON uses the optional `rectangularSection` and `rectangularSectionPlacement` objects.
`ModelPart.ResolveRectangularMemberGeometry()` returns the placed base prism.
`ModelPart.ResolveFittedRectangularMemberGeometry()` returns the four corners of each end
and their outward normals after a supported fitting changes the prism. It checks that the
end faces remain at least 0.001 mm apart along the axis at each corner. When the method returns
null, the base prism is available through the original method if the placement is supported.
Straight PL cutting operands of form 0 or 10 use the same objects. Placement is available
for supported centered and side-aligned cutters without rotation or offsets. A form-0 numeric
cutting operand without a profile prefix can use plane code 0 and depth code 2 with zero section shifts
and inward end offsets. It keeps the saved dimension order and shifts the center by minus half the
second dimension along local Z.
`ModelPart.ResolveRectangularCutGeometry()` returns the placed finite prism in model millimetres.
The start center must agree with the saved origin. A reference end slightly off the saved axis
can be projected onto it within the stored coordinate tolerance.
For supported straight PRMD cutting operands, `ModelPart.TaperedRectangularSection` gives the
height along local Y and width along local Z in millimetres at each stored endpoint.
Native JSON uses the optional `taperedRectangularSection` object with `start` and `end` sections.
`ModelPart.ResolveTaperedRectangularCutGeometry()` returns both placed contours in model millimetres.
The returned section's `ResolveRectangularCutPrismGeometry()` gives the four side
planes and two end planes. Supplying a nearby outward contact plane aligns the end
contour along the tool axis within 0.0001 mm per vertex. The adapter locates that
contact plane on the target mesh before building the cavity.
For supported horizontal three-point arcs, `ModelPart.PolybeamRectangularPlacement` and the native
JSON object `polybeamRectangularPlacement` give the center offsets along model Z and radially outward
from the reference arc. `rectangularSection` gives the vertical height and radial width.
`ModelPart.ResolveRoundPolybeamGeometry()` returns the stock geometry of a supported hollow round
polybeam or solid round quarter bend. It provides the circular section, bend and its two endpoints, plus
the endpoints of any tangent legs, all in model millimetres. For legacy environments that define
additional solid round bar prefixes, pass the exact prefixes through `TdbReadOptions.RoundBarProfileAliases`.
The aliases use the built-in `D` profile's single diameter in millimetres.
`TeklaModel.ResolveRoundPolybeamExtensions()` resolves a narrower coaxial cylinder at the incoming leg
from an unshared type-38 operand whose saved end matches the leg's start. Scene output joins the
extension and stock at the shoulder and models the verified solid sweep with octagonal sections.
`ModelPart.ResolveRectangularPolybeamGeometry()` returns the inner and outer circular boundaries
in model millimetres. A supported vertical fitting sets each arc endpoint where its circle crosses the
plane. Passing `applyFittings: false` returns the untrimmed boundaries.
`ModelPart.BentPlateGeometry` and native JSON `bentPlateGeometry` expose the width, thickness,
width axis and both ordered side contours of a supported three-point BPL polybeam with one sharp fold.
All coordinates and dimensions are in model millimetres.
`ModelPart.HasOverlappingBentPlateFold` and native JSON `overlappingBentPlateFold: true` identify a sharp
fold where the inner miter extends beyond the outgoing leg. The scene retains the part metadata and
reports a `NoGeometry` diagnostic without emitting a mesh.

For supported straight UPE and MC parts, `ModelPart.ChannelSectionPlacement` gives the center shift along
local Y as a fraction of the section height. The outside of the web lies at the reference line along
Z and the flanges open in the positive Z direction. Native JSON uses `channelSectionPlacement`.
`ModelPart.ResolveChannelMemberGeometry(profileCatalog)` uses the exact section and returns the placed web
centers and unit axes. For sloped MC flanges the stored K10 origin must also agree with the center of
the section envelope. `ModelPart.ResolveRectangularHollowMemberGeometry(profileCatalog)`
returns the placed section centers, unit axes and exact catalog dimensions of a supported centered tube.
Positions and dimensions are in model millimetres.

`ModelPart.GeometryOperations` links a target part to its stored operands through active table 16
rows. Each operation exposes its `Relation` and `Operand` from the model's part records.
`IsBevelCut` identifies a decoded triangular type-39 bevel tool. Such a tool is also reported by `IsCut`.
Native JSON includes `geometryOperations` with the relation ID, stored type code and operand ID,
and tags linked part-cut operands with `isCuttingOperand`. For supported PL and BL cutting operands,
`CenteredPlateGeometry` gives the two face contours. A BL tool's stored contour frame already
includes its centered depth offset. The target's native geometry describes the
base body. Scene, HTML and IFC omit cutting operands from their exported elements.

`ResolveContourCutGeometry(profileCatalog)` resolves the original face boundaries of a
supported PL, BL or numeric contour tool. `ResolvePlateThroughCutGeometry(plate)` gives
the intersection of an explicitly decoded straight-edged tool with both face planes of the
target plate, in model millimetres. Its in-plane shift describes the offset between the
positive and negative face contours for a slanted tool. Clip the contours to the plate
boundary to determine the removed material.

`ModelPlateGeometry.ResolveConvexPrismGeometry()` resolves the lateral and end planes
of a convex straight-edged contour. `ModelPartGeometryOperation.ResolveFiniteCutPrismGeometry()`
provides the same plane representation for supported straight rectangular tools and
triangular bevels. Origins use model millimetres and all normals point outward.

`TeklaModel.PlaneOperations` gives the fittings (type 9) and plane cuts (type 12) in stored relationship order.
`ModelObject.PlaneOperations` gives the operations targeting that object, including parts, cutting operands and
other objects represented in the model. Each `ModelPlaneOperation` links the target and the operation object
and exposes its active table 16 relationship, table 3 coordinate system and table 47 directions. Its `Normal`
is the normalized cross product of the two directions in stored order. Native JSON writes an optional
top-level `planeOperations` array with these links and their geometry. The stored table 3 length appears as
`coordinateLength` independently of the target's length.

`ModelPart.ResolveEndFittings()` assigns type-9 fitting planes to the nearer end of the stored straight reference
axis in model millimetres. The fitting with the latest relationship creation TimeId takes precedence
on each end. Fittings with tied or unavailable creation times must describe the same plane to resolve
that end. A fitting through the midpoint makes the assignment unresolved. Projection onto the section
and verification of the separation between end faces depend on the section geometry.
`ModelPart.ResolveStraightSectionFit(endVertices)` accepts the placed boundary vertices of both base
ends of a straight polygonal extrusion in model millimetres. It returns signed axial displacements in
input order and outward normals for the fitted caps. Include the vertices of all contours. The method
returns null if a fitting cannot be assigned, does not move the section, or leaves less than 0.001 mm
of axial separation at any vertex.

## Scene adapter

`TdbIO.Scene` (a separate package) turns a `TeklaModel` into an IOScene scene document in metres:

| Type | Use |
| --- | --- |
| `TdbSceneReader` | `Read(path, options)` and `Read(model, options)` convert a model database or an in-memory model into a scene. |
| `TdbSceneOptions` | `ModelKey`, `IncludeBolts`, `IncludeWelds`, `GenerateGeometry`, optional `ProfileCatalog` for fixed sections and rectangular proxy dimensions, optional `ShapeCatalog` for items, optional `ReinforcementCatalog` for supported bars and groups, and optional `ReinforcementModelOptions` for supported plane-cut bars. |
| `TdbSceneResult` | `Document`, `Diagnostics`, `GeometryDiagnostics`, `MetresPerUnit`, `ElementCount`, `PartCount`, `ElementsWithGeometry`, `CenteredPlateCount`, `CatalogISectionCount`, `RoundSectionCount`, `RectangularHollowSectionCount`, `CatalogAngleSectionCount`, `ParametricAngleSectionCount`, `RectangularSectionCount`, `CatalogChannelSectionCount`, `TaperedISectionCount`, `CatalogShapeCount`, `CatalogOutlineCount`, `ParametricProfileCount`, `StraightReinforcementCount`, `BentReinforcementCount`, `StraightReinforcementGroupCount`, `BentReinforcementGroupCount`, `BoltPassageGroupCount`, `ProxyBoxCount`, `GeometryCount`. |
| `TdbGeometryDiagnostic` | One finding about proxy dimensions or missing geometry: `Kind` (`FallbackDimensions`, `NoGeometry`), `ElementId`, `SourceId`, `Profile`, `Message`. |

Pass saved DB1 views through `TdbSceneOptions.ModelViews` to generate named viewpoints with the
saved projection. The saved orientation selects the view plane axes or the 3D display axes.
An unknown orientation uses the display axes. Missing or unknown projection codes use
orthographic framing. The scene options accept object group filters and an object representation.
`TdbSceneResult.ViewpointBounds` gives their clipping bounds in metres. For axis-aligned view planes
the bounds also apply the saved view depth. The viewer framing is calculated from the bounds.
`TdbSceneResult.ViewpointHiddenElements` supplies native part, bolt passage, weld and reinforcement element IDs
when the saved visibility settings exclude them. Objects whose stored parent chain reaches a decoded connection or macro component use the component settings.
`TeklaModel.FindOwningComponent(id)` returns the nearest recognized component through that chain.
Other objects are hidden when both switches for that type are off. Bolt passages use the bolt hole switches.
Included reference models use the general reference-object switch. Hidden reference geometry and properties remain in the scene.
An empty list clears that restriction when the user selects another saved view with available visibility
settings. A category remains visible when either of its switches is on.

Pass the result of `Db1Document.ReadGridPlaneGeometry()` as `TdbSceneOptions.GridPlanes` to include
labeled straight grid axes in the scene. Scene groups the axes by parent grid and puts axes
with unresolved parents in a shared group. IOViewer displays the axes in its grid overlay.

Bolt passages are displayed as blue axis segments.
Set `TdbSceneOptions.TransparentParts` to display model parts at 50% opacity while keeping reinforcement opaque.
Set `TdbSceneOptions.IncludeReferenceModels` to include saved external references in a DB1 scene.
The adapter uses the current revision's local TrimBIM cache and applies the saved
scale, axes and origin. Repeated placements use separate scene models and share
the converted geometry from the common cache. An unambiguous IFC GlobalId match
within one insertion adds a `Tekla object GUID` property to that element. The
property identifies the saved child in the host database. The element keeps its
source IFC GlobalId. Malformed saved identities produce a warning while the linked
geometry remains available. Missing caches and unresolved
placements are reported in `Diagnostics`. Set `ReferenceModelDirectory` when passing
a `TeklaModel` from memory, or to override the database folder used by `Read(path)`.
`VisibleReferenceModelGuids` optionally filters the set of placements by the visible
GUIDs from a caller-selected `xs_user.*` file. The CLI exposes these options as
`--reference-models` and `--reference-visibility <file>` for scene JSON and HTML.

When `IncludeBolts` and `GenerateGeometry` are enabled, the adapter draws confirmed axis passages
and available round hole rims from `ModelBolt.ResolveHoleGeometry(profileCatalog)` as blue line
segments in metres. For straight-edged centered plates, the adapter also subtracts
confirmed round openings whose rims match both full thickness faces. Straight
members use the same rims to cut through supported planar face pairs on the
reconstructed solid. These cuts belong to part geometry and are independent of
the bolt group visibility option.
It adds the split-plate segments after the base geometry segments so existing scene
identifiers stay stable. A bolt group without a confirmed segment still appears in the hierarchy.
For a uniquely resolved stored bolt attribute record, the Bolt Group property set also exposes the
saved catalog standard, stored point count, positive nominal bolt diameter, signed hole tolerance,
and configured round hole diameter when available. Measurements use metres with millimetre display
text. The configured round diameter does not describe the dimensions of a slot or an actual cut.
Unavailable or invalid fields are omitted; this metadata does not depend on geometry generation.

`ReinforcementCatalog.Read(path)` and `Read(stream)` read the grade, size, nominal diameter and
actual diameter from `rebar_database.inp`. `Entries` preserves file order and reports diameters
in millimetres. `TryGetActualDiameter(grade, size, out diameter)` matches labels exactly and
requires matching rows to agree on the actual diameter.

Pass the catalog through `TdbSceneOptions.ReinforcementCatalog` to draw supported straight single
bars, single-bend bars, hook-free U-shaped bars and U-shaped single bars with identical outward semicircular hooks. The adapter uses the
actual diameter and builds a capped circular mesh. It attaches the bar to its host part when the
part is present in the scene. The scene supports these paths without plane operations. For supported straight, single-bend and hook-free U-shaped groups,
one scene element owns a mesh instanced at the translated locations. Other configurations
remain available as native model data.

Generated groups use their own model identity. The adapter instances the mesh of a
confirmed translated group and draws separate cylinders for the axes of a confirmed
plane-cut group. Set `ReinforcementModelOptions` to the matching model options
document to enable the latter geometry.

The adapter builds closed meshes from simple centered base plate contours, including concave boundaries.
Circular edges are sampled in steps of up to five degrees. With a supplied catalog, the adapter
also extrudes supported I-sections for straight parts with `ModelPart.ISectionPlacement`
and usable local axes. A confirmed round bolt axis through both flanges can produce openings
across their root fillets when the bore clears the web. When round passages intersect and are
normal to the same face pair, the adapter can subtract their combined outline.
The placement gives the shift of the
section center along local Y as a fraction of its height and along local Z as a fraction of its width.
With plane code 0 or 1 and depth code 1, the catalog section center shifts by half its width along positive
local Z. The resolver checks the resulting start center against the stored K10 origin.
Native JSON includes the factors in `iSectionPlacement`. `HasDefaultPositioning` continues to report an active table
119 record whose bytes after the ID are all zero. The scene extrudes centered circular sections
from native D and PD profiles. The optional catalog also provides circular and rectangular hollow
sections for centered parts, fixed angles with matching nominal dimensions, and channels with supported
placement. Without catalog radii the adapter also supports the parametric `L135×85×10` angle. The scene builds
straight rectangular parts from their native dimensions and supported placement.
The adapter uses `TeklaModel.ResolveRoundExtensions()` to build a single stepped mesh for each
resolved type-38 relationship.
For straight round and rectangular parts and tapered I-sections the adapter triangulates the fitted contours from the
native model. For the other reconstructed straight profiles it uses `ModelPart.ResolveStraightSectionFit()`
to position the end rings and set cap normals. The longitudinal wall normals follow the base section.
Other parts with usable axes get rectangular proxies. The adapter subtracts supported straight-edged PL tools
that span both faces of a straight-edged centered plate. Parallel cuts use a plate-local grid with a spacing of
0.00001 mm. When a cut detaches a fragment with no holes and its entire outline lies within 0.0001 mm of
one cutter edge, the adapter omits that fragment from the mesh if another component survives.
Inclined cuts use separate sections on a 0.00000001 mm grid. The adapter connects corresponding
wall edges when the inclined tools have disjoint swept bounds and the cut boundaries keep the same edge
intersections through the thickness. If it cannot verify the correspondence, it applies the supported parallel cuts.
The adapter uses the five planes of a supported triangular bevel tool to subtract its finite prism.
Use `ModelPartGeometryOperation.ResolveISectionCutGeometry(catalog)` to read a centered, straight
I-section tool with supported perpendicular fittings. It returns the catalog section and its finite
positioned ends. The scene subtracts the sampled section outline as one operation, including the root radii.
For supported targets with matching end contours perpendicular to the tool, the scene can also
close a blind cut by subtracting the section only between the saved tool ends.
For reconstructed straight catalog profiles it also subtracts supported convex plate-shaped tools with
straight edges, using both saved face planes and all lateral planes. A tool can be thinner than the part.
The mesh can contain holes and separate pieces. A fully consumed plate remains as an element with no mesh.
After fitting a reconstructed straight section or building a reconstructed plate, the adapter applies the linked
plane cuts (type 12). It clips the triangle mesh to the negative half-space of each plane in relationship order.
For centered plates with circular edges, the adapter samples the plane's intersections with the stored
arcs on both plate faces before clipping the mesh.
The adapter closes the section with a face normal pointing toward the removed material and respects any holes
in the section. If a cut cannot form a closed section, the adapter retains the mesh from the preceding operation.
A fully consumed element has no mesh.
`ElementsWithGeometry` counts every mesh.

## Profile catalogs

`TdbFile.Open` recognizes gzip-compressed version 10 profile catalogs (`profdb.bin`).
`ProfileCatalogDocument.Profiles` reads the name index in file order with each entry's
ID, any stored link to another profile ID and the unclassified words at offsets 8 and 12.
Names can repeat. `Properties` returns the numeric properties and their stored codes in file
order. `TryGetDimensions(name, out dimensions)` returns the height and width in millimetres
for a unique exact name. It uses the verified section dimensions for imperial wide-flange
and angle entries and supported sloped-channel entries. These layouts return false when
section validation fails. The standard lookup reads codes 2 and 3 and requires a single
positive value per dimension.
`Definitions` reads fixed profile names and shape codes. `TryGetParallelISection` resolves a
unique doubly symmetric I-section with parallel flanges and returns its dimensions and root
radius. It requires matching fixed profile and index names, the I-section shape code, a zero
or absent flange slope, and dimensions consistent with the catalog cross-sectional area.
`TryGetCircularHollowSection` resolves a circular hollow definition with a unique name,
diameter and wall thickness that agree with its catalog area. `TryGetRectangularHollowSection`
resolves a fixed rectangular hollow profile when the outside dimensions, wall thickness and
corner radius agree within 1% with the recorded area, exposed area per metre and both moments of inertia.
`TryGetAngleSection` resolves an equal-thickness angle with a unique exact name. It returns the
nominal dimensions and root and toe radii after checking the exposed area per metre and any recorded
cross-sectional area.
`TryGetParallelChannel` returns the dimensions and root radius of a channel with parallel flanges
and sharp tips. It checks the recorded section area, exposed area per metre and major-axis
moment of inertia.
`TryGetChannelSection` also resolves supported family 9, shape 9001 channels with sloped flanges.
Their section includes the saved slope, thickness at half width, and circular root fillets.
`TextProperties` keeps the saved property code and string reference. Its `Value` is available when
the reference resolves to a unique name index row. `PropertyDefinitions` returns stored property names,
symbols, labels, profile types, quantity codes and order numbers. The stored codes are retained for
comparison with the raw sections.
`Sections` exposes the raw rows with their marker bytes, and `Trailer` holds the final eight
bytes. `ToJson()` and `WriteJson()` export the headers, definitions, index, properties and trailer.

## Material catalogs

`TdbFile.Open` recognizes gzip-compressed version 3 material catalogs (`matdb.bin`).
`MaterialCatalogDocument.Grades` reads material names, the three alternate names, the stored
type and its decoded category, profile and plate densities in kg/m³, elastic modulus in Pa,
Poisson ratio, thermal expansion, and the active design code.

Use `FindGrade(part.Material)` with a DB1 part to look up its grade in the matching catalog.
Lookup is case sensitive and accepts an exact grade name or alias. A name claimed by more than
one record returns null. Unknown category codes remain available as `TypeCode`.

`Properties` keeps the stored grade and property names, values and row offsets in file order.
`IsInteger` distinguishes signed 32-bit integers from floating-point values. The catalog retains
repeated properties and records whose grade is absent from the grade section.
`GetProperties(gradeName)` selects the exact stored grade name. Call `FindGrade(alias)`
first if the input is an alternate grade name.

`PropertyDefinitions` and `Labels` provide the saved definition names, label keys and display
text. Use `FindPropertyDefinition(property.Name)` and then `FindLabel(definition.Label)` to
look up a definition and its label by exact, unique keys. A definition may store display text
directly. Other definition fields and the 320-byte section remain available as raw bytes.

`Sections` exposes the raw section rows and `Payload` retains the unpacked bytes.
`ToJson()`, `WriteJson()` and `tdbio export matdb.bin` export the section headers, grades,
numeric properties, definitions and labels.

## Shape catalogs

`ShapeDefinitionDocument` reads version 1.0 and unversioned legacy `ImportPart` XML from `Shapes`.
Its `ShapeId` identifies the definition and its separate `GeometryId` identifies the mesh.
`ModelPart.CatalogShapeId` matches `ShapeId` for supported catalog items. Legacy definitions expose
the stored `IsSolid` flag and optional `CoordinateSystem` with the original axis vectors. Omitted
components of legacy extrema and coordinate vectors are read as zero. The native JSON includes the
stored fields for each layout.

`ShapeGeometryDocument` reads raw or gzip-compressed `Polymesh` XML, including legacy roots with direct `Point` elements.
It keeps the points in shape coordinates,
each face's zero-based outer and inner loops, and the explicit stored edges. Both document types expose the
unpacked XML and can write native JSON with `ToJson()` or `WriteJson()`.

`ShapeCatalog.Open(path)` reads a model folder or a Tekla `.tsc` export of a single shape.
Legacy catalogs may store definitions and meshes together in `Shapes`. Their mesh GUID comes from the XML root.
The archive links the
shape GUID to the geometry GUID and supplies a `Polymesh` document. Entries are read in memory and the gzip wrapper
is bounded by `TdbReadOptions.MaxUnpackedLength`.
`ShapeCatalog.OpenSearchPath(paths)` searches folders and `.tsc` files in the supplied order. The first entry for each
shape GUID and each geometry GUID takes precedence. A definition can refer to a geometry from another source.
Missing subfolders are skipped. An ambiguous entry in the first matching source remains unresolved.
The `TryGetGeometry` overload that takes a `ModelPart` returns the exact catalogue geometry together with its model placement.
It accepts the stored `CatalogShapeFrame` or checks depth code 2 with neutral positioning fields. In that
case, the shape must be centred along local Z and the K10 origin must lie half the shape depth behind
the K13 reference point along Z. The returned frame already contains the shift.
`TryGetPlacedGeometry` also verifies the axes and returns a right-handed `ModelShapePlacement`
with unit axes and helpers for transforming shape points and directions into model space.
Set `TdbSceneOptions.ShapeCatalog` to triangulate and place those shapes in scene or HTML output.
The adapter applies solid cuts to closed meshes and draws open shapes as surfaces.

## Files next to the model

| Type | Use |
| --- | --- |
| `GuidMapperDocument` | A `guid.mapper` file with `HeaderLine` (raw bytes), `Pairs`, and `FindMappedGuid(first)`. The lookup returns `Second` from the matching line, or null. |
| `GuidPair` | `First` and `Second`. Each `First` is unique. A `Second` can occur on multiple lines. |
| `IdRangeDocument` | An id range file (`.idrm`) with `Next`, `Ranges`, and `FindRange(value)`. The lookup returns the first containing range in file order, or null. |
| `IdRange` | `Start`, `Id`, `Field20` (raw), `Length`, and `EndExclusive` (64-bit). |
| `HistoryDocument` | The SQLite 3 header of a `history.db` file, with `PageSize` (raw), `PageCount` and `Length`. |

### Model history

`TdbFile.Open` reads the history header. To load the revision and object action rows, call
`HistoryDocument.ReadChanges(path)` or `HistoryDocument.ReadChanges(stream)`. The reader supports the known
UTF-8 Tekla history schema for `revision`, `model_item`, and `model_item_revision`. It reads a saved copy of the
main database file. Journal and write-ahead log contents are outside this snapshot.

`HistoryChanges.Revisions` lists the revision ID, raw Unix seconds, commit flag and author ID.
`TimeUtc` converts the stored time to UTC and returns null for a missing or out-of-range value.
`HistoryChanges.ObjectActions`
links each action with its revision ID and item ID and exposes the object's model GUID, type and raw action code.
`Kind` reports `Added`, `Modified`, or `Removed` for codes 1, 2, and 3. Other values and `null` give `Unknown`.
Join `HistoryObjectAction.ObjectGuid` to `ObjectRow.Guid` in DB1 table 1. Both are stored in
network byte order. `ObjectType` uses the same codes as `ObjectRow.Type`.
`CreationTimeGuid` and `ActionTimeGuid` contain the identifiers stored on the item and on the action,
respectively, in .NET GUID byte order. `OwnerId` identifies the history
item's owner. Author and owner IDs are local to the history database. The API preserves missing
values as `null`. `TdbReadOptions.MaxUnpackedLength` caps how many bytes are read.

`Db1Document.ReadHistoryObjectReferences(history)` links those actions to the
corresponding DB1 snapshot. It returns one entry per action in history order.
The match uses a nonempty GUID and, when present, the action's object type.
`ModelRows` contains every matching table 1 row in DB1 file order, including
deleted or superseded rows with their TimeIds. An empty list represents an
action with no matching row in the supplied snapshot.

## DSTV NC files

| Type | Use |
| --- | --- |
| `Nc1Document` | One part. `Comment` is the first comment after `ST`. `Fields` keeps the first 20 fields of the `ST` block. `OrderIdentification`, `DrawingIdentification`, `PhaseIdentification`, `Mark`, `Material`, `Quantity`, `Profile` and `ProfileTypeCode` give the first eight slots by their standard names. `Quantity` is null when its field is not an integer. `Length` and `SecondaryLength` give the first and optional second value from field 9 in file order. When the profile type is `B`, `Profile` may hold a short form of the profile name. |
| `Nc1Block` | `Code` (two characters), `LineNumber`, `RawLines` (the body as written, including comment lines) and `Lines` (parsed for exterior contours, hole blocks and plane definitions). |
| `Nc1Line` | `Label` (the stored face code, absent for numbered geometry and optional on later rows of standard contours) and `Values`. |
| `Nc1Token` | `Text` (with any letter codes, so `-0` and `0u` stay as they are), `Number`, `Prefix` and `Suffix` (lower-case codes or null). |

Fields 10–14 expose the profile height, flange width, flange thickness, web thickness and radius slots in millimetres.
`PlateDimensions` returns the nominal length, width and thickness in millimetres for profile code `B`.
It uses the first length in field 9 and the plate values in fields 10 and 13.
`MassRate` and `PaintingSurfaceRate` return fields 15–16 as stored.
`WebStartCutAngle`, `WebEndCutAngle`, `FlangeStartCutAngle` and `FlangeEndCutAngle` give fields 17–20 in degrees.
`PieceText` contains the four trailing text slots with their structural indentation removed, including empty slots.

`Nc1Block.ReadContourEntries()` returns typed `AK` and `IK` rows with the face, stored XY coordinates,
dimension reference, signed radius and both edge preparation pairs. Omitted preparation pairs read as zero.
Interior contours are decoded from `RawLines` when requested. An empty, malformed or open interior contour
throws `InvalidDataException` with its location, while the original text remains readable. A notch annotation identifies
a corner operation in the sequence of entries. `ReadHoles()` returns the face, stored XY coordinates,
dimension reference and diameter of `BO` rows. `OperationCode` preserves the optional code before
the diameter and `Operation` interprets it. `Depth` distinguishes a missing depth from an explicit
zero. `Extension` preserves the optional width, height, angle and the code before the width, if supplied.
Compact rows can join adjacent numeric fields at defined letter codes. An absent dimension-reference
code is `Previous`. The coordinates stay in the original DSTV reference frame. Use `Lines` for parsed
tokens and `RawLines` for the exact original text. See the [DSTV contour and hole specification](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=10).

An `En` block defines an additional plane numbered 0 through 9. Its `Nc1Block.Plane` stores
the origin, the point on the local X axis and the point on the local Y axis as written in
the part's coordinate system. A numbered geometry block uses the preceding definition of
its number, even when the same number is redefined later. An undefined plane reference
throws `InvalidDataException` at the block code.
`ReadContourEntries()` also decodes `An` and `In`, and `ReadHoles()` also decodes `Bn`.
Their XY coordinates stay relative to the plane, with `Nc1Face.Unknown` because the face
letter is absent. Numbered text blocks (`Sn`) also expose their plane.
See the [DSTV plane specification](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=16).

`Nc1Block.ReadMarkingEntries()` decodes powder (`PU`/`Pn`) and punch (`KO`/`Kn`)
contours as stored XY, dimension reference and signed radius. For a numbered marking,
use `Plane` for its reference plane. A standard marking gets its face from the first
row. The reader decodes these contours on request and reports malformed, empty or open
contours with their source location. The original rows are available through `RawLines`.
See [DSTV contour marking](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=12).

`Nc1Block.ReadTextMarks()` decodes `SI` and `Sn` on request. Each mark holds its face,
stored XY, dimension reference, angle in degrees, integer text height in millimetres,
mode code and text. Use `Plane` with `Sn`. The mode is `r` to follow the turned piece,
`z` to require all parameters, or null to keep the text position. The text preserves
spaces beyond its structural separator and mode slot. Use `RawLines` for the original
row, including numeric padding. A malformed mark throws `InvalidDataException` with its
source location. See [DSTV text marks](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=12).

`Nc1Block.ReadProfileContours()` decodes the cross-section of a user-defined `SO`
profile from its `PR` block. Each vertex gives the stored Y, Z and signed radius in
millimetres. The `+` or `-` marker identifies an exterior or interior contour. Returning
to the first Y/Z pair closes that contour. The closing row stays in the returned vertex
list, and successive contours can have the same marker. Malformed rows and unclosed
contours throw `InvalidDataException` with their source location on enumeration.
`RawLines` still gives the original text. See the [DSTV profile block](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=19).

`Nc1Block.ReadBends()` decodes `KA` rows on request. Each bend gives two points in
the flat part's XY plane, a signed angle in degrees and the optional radius in
millimetres. A positive angle describes bending towards positive Z. A missing radius
is null and an explicit zero is preserved. A malformed row or coincident endpoints
throws `InvalidDataException` with the row's source location. `RawLines` gives the
stored text. See the [DSTV bending block](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=18).

`ReadCutPlanes()` decodes `SC` rows into a point on each cut section and the three
stored components of its outward normal. `ReadLengthTolerances()` returns the minimum
and maximum tolerance of each `TO` row. `ReadCamberPoints()` returns the face and stored
XY dimensions of each `UE` row. The methods decode on enumeration, report invalid rows
with their source locations and preserve the source text in `RawLines`. See the
[DSTV cut, tolerance and camber blocks](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=15).

`ReadInformation()` returns the descriptions and contents from the `IN` block in
file order, including repeated descriptions and empty contents. The first colon
separates the two fields. Later colons stay in the content. Surrounding spaces are
trimmed, with original padding and punctuation available in `RawLines`. An invalid
row reports its source location. See the [DSTV information block](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=20).

Lines starting with `**` at column one are comments. They are kept in
`Nc1Document.LeadingComments` before `ST`, or in the preceding block's `RawLines`,
including trailing comments in `EN`. Typed readers skip these comment lines.
Prepend `LeadingComments` to each block's code and raw body in file order, then join
with CR LF and add a final CR LF to recover the original bytes.
See the [DSTV comment rule](https://help.trimble.com/dist/sxf/document/dstv_nc_eng.pdf#page=5).

## Templates and reports

| Type | Use |
| --- | --- |
| `TemplateDocument` | A template (`.tpl`) or report template (`.rpt`): `EncodingName` and `Root`. |
| `TemplateBlock` | `Keyword`, `Instance` (or null), `Properties` (in file order, repeated keys kept), `Blocks` and `GetValue(key)` (the first property with that key, ordinal, or null). |
| `TemplateValue` | `Kind`, `Text` (the unescaped string, the number or identifier as written; empty for a tuple), `Number` (for numbers) and `Items` (for tuples). Expressions inside strings are not evaluated. |
| `TemplateValueKind` | `String`, `Number`, `Identifier`, `Tuple`. |
| `ReportDocument` | A finished report (`.xsr`): `EncodingName`, `Lines` (split on CR LF, the leading form feed removed), `PageStarts` (indexes of the lines that began with a form feed) and `EndsWithLineBreak`. Columns are not parsed. |

Template numbers can include an exponent such as `-2.375e-15`. `TemplateValue.Text`
keeps the saved spelling and `TemplateValue.Number` gives the value at .NET `decimal` precision.

Without `TdbReadOptions.TextEncoding`, the encoding of a template or report is chosen from its bytes: UTF-8 after a UTF-8
byte order mark; `ascii` when every byte is below 0x80; `utf-8` when the bytes are valid UTF-8; otherwise `cp1251` when at
least half of the bytes from 0x80 are 0xC0 or above, else `cp1252`. One encoding is used for the whole file. A byte the
chosen code page does not define is an `InvalidDataException` at its offset: bytes are never replaced to make the text
decode. A forced encoding is used as given, without its own byte order mark.

The text values of table rows follow the same order without the byte order mark steps, and
`TdbReadOptions.TextEncoding` given to `TdbFile.Open` applies to them as well. Each value is `ascii` or `utf-8` when its
bytes are; for the other values of a model database one code page is chosen for the whole file, counting the bytes
from 0x80 of all of them in the typed tables, because a short value such as `№5` holds too few bytes to tell the pages
apart. The sections of a DBV@ file have no table key, so there the page is chosen for each value. The choice between `cp1251` and `cp1252`
counts bytes from 0xC0, which hold Cyrillic letters in 1251 and Latin letters with diacritics in 1252: give the encoding
for a model saved with a Western European page (`tdbio export model.db1 --encoding cp1252`).
For Japanese text saved in Windows code page 932, pass `tdbio export model.db1 --encoding cp932`
or provide code page 932 through `TdbReadOptions.TextEncoding`. The string pool joins the saved chunks
before decoding, including when a multibyte character spans a chunk boundary.

## Object groups

The native reader accepts versions 1.04 and 1.05 of object group definitions, including view
filters (`.VObjGrp`), selection filters (`.SObjGrp`), and representation groups
(`.PObjGrp`). It uses the text decoding rules for templates and reports.

`ObjectGroupDocument.Rules` contains every row in file order, including disabled
rows. Each `ObjectGroupRule` preserves its parentheses, property and comparison
tokens, labels, connector and literal value. The value retains quotes and the
stored control separators. `TdbFile.Open` reads the rules for inspection.

`ObjectGroupDocument.CreateModelFilter()` builds a predicate for native model
objects. The object-type rule supports parts, assemblies, bolt groups, welds,
reinforcement and pour objects. Reinforcement includes generated groups.
Supported properties include part name, profile, material, class, phase and
numbering, assembly name and numbering, pour type, and template `NAME` and
`MAINPART.NAME`. The primary-part rule uses the resolved assembly main part
and accepts equality or inequality against `1` (main) and `0` (secondary).
A part with no resolved primary-part status follows the caller's
`includeUnresolved` choice. Part rules for the string attributes `TSD_STATUS`
and `TEDDS_DOCUMENT` use the stored value and treat a missing value as empty.
Supported comparisons include numeric bounds, equality, inequality, string
containment and matching the end of a string (`*ENDS*`). String patterns are case sensitive and accept quoted values,
multiple values, `*`, `?`, and square
bracket alternatives. Disabled rows are ignored. Mixed AND and OR at the same
level require explicit brackets. An unsupported rule or unbalanced expression
returns null so the caller can keep the view's type visibility.

Call `CreateModelFilter(materialCatalog, includeUnresolved)` for template
`MATERIAL_TYPE` rules. The reader looks up a part's saved grade, or the main part's grade
for an assembly. The [Tekla material type values](https://help.trimble.com/doc/tekla-structures/2026/material_type)
are `STEEL`, `CONCRETE`, `TIMBER` and `MISCELLANEOUS`. Missing or ambiguous grades
and types outside that set produce an unresolved result. `RequiresMaterialCatalog`
identifies groups with an enabled material type rule.

For named viewpoints, `TdbSceneOptions.ModelViewFilters` accepts group documents
keyed by the exact saved filter name. `TdbSceneReader` combines the matching
group with the saved object-type switches for rendered model objects. Grid
axes, reference models and structural hierarchy remain available. See the
[documented Tekla filter rules](https://support.tekla.com/cs/doc/tekla-structures/2026/mod_possible_values_in_filtering)
and [pattern syntax](https://support.tekla.com/cs/doc/tekla-structures/2025/mod_wildcards).

## Object representations

`ObjectRepresentationDocument` reads versions 1.03 and 1.04 of the `.rep`
format. It exposes ordered group names, color and visibility codes, the optional
attribute name, RGB channels and stored analysis utility thresholds.

`ObjectRepresentationDocument.CreateEvaluator(groups)` prepares rules for
native `ModelObject` instances. Supply named `.PObjGrp` documents by their exact
name. The evaluator returns the selected RGB override and opacity from
`Evaluate(object)`, or null when the object uses its default appearance.
Its `Issue` describes unsupported saved settings.
Pass the material catalog to `CreateEvaluator(groups, materialCatalog)` when groups
use template material types. `TdbSceneOptions.MaterialCatalog` supplies the same catalog
for saved viewpoint filters and appearance groups. Viewpoint filters keep objects with
unresolved material types. Appearance groups require a confirmed match.
`ObjectRepresentationRule.Opacity` converts visibility codes
0 through 10 to 8-bit alpha. It returns null for В«As isВ» and unsupported codes.
The earliest matching rule with an explicit visibility sets opacity. Color comes
from the first matching row that specifies it among rows with explicit visibility.
Supported colors are explicit RGB and color by class. Color-by-class rules and
unsupported colors return a null RGB override so the caller can use its default
color with the selected opacity. An unsupported visibility code or required
group leaves the default appearance in effect.
`TdbSceneOptions.ObjectRepresentation` applies these rules to the converted model
using groups from `RepresentationGroups`. The adapter resolves default colors and
reports evaluation issues as scene warnings. `TransparentParts` sets the opacity of
parts with drawable geometry.

`TeklaClassPalette.GetColor(classNumber)` returns the default class RGB used
for parts and reinforcement, with classes above 14 cycling through 1–14.
Negative values have no default class color. Representation rules and view
opacity are applied separately.

See the [Tekla representation settings](https://help.trimble.com/doc/tekla-structures/2026/mod_creating_object_representation_settings).

## Limits

| Limit | Value |
| --- | --- |
| Bytes read into memory, unpacked | `TdbReadOptions.MaxUnpackedLength`, 1 GiB by default; checked against the gzip size field before unpacking |
| Gzip | one member, header flags 0, size and CRC-32 checked |
| `.nc1`, `.tpl`, `.rpt`, `.xsr`, object group and object representation size | 16 MiB; reading stops there (or at `MaxUnpackedLength` when it is smaller) |
| `.nc1` line length | 4096 characters |
| Template block depth | 64 (the root is level 0) |
| Template tuple nesting | 64 levels |
| Row size of a `.db1` table section | 1 to 65536 bytes, at most as many descriptors as row bytes |
| Row size and descriptor count of a DBV@ table section | at most 1 MiB and 4096 |

The compressed data must end exactly where the 8-byte gzip trailer starts, so a second member or any other bytes after
the compressed data are an error. A plain file of an unknown kind is rejected after its first 64 KiB are read. Gzip data is read and unpacked
(up to `MaxUnpackedLength`) before its kind is known, so an unknown gzip kind is rejected after unpacking.

## Diagnostics

The library never writes to the console and has no logging. Problems are reported only as exceptions and as
`Warnings`. The `tdbio` command line tool writes the warnings to standard error.

Every type is also in the [API reference](api/TdbIO.yml), generated from the XML documentation.
