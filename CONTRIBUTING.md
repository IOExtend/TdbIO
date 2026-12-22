# Contributing to TdbIO

## Reporting bugs

Open a [GitHub issue](https://github.com/IOExtend/TdbIO/issues) with:

- The Tekla Structures version that saved the file and the file extension.
- The tdbio version (`tdbio --version`) or the package version.
- The command line or API call used, with confidential values removed.
- The output of `tdbio info` for the file and the first 64 bytes of the file in hex.
- Expected and actual results, including relevant error messages.

Do not attach Tekla Structures models or files that contain confidential data. The header bytes and a short
description are enough to start; a whole model is never needed.

Report security issues through GitHub private vulnerability reporting in
the Security tab. Do not open public issues for security vulnerabilities.

## Proposing changes

Open an issue first for larger changes so the scope and approach can be
discussed before implementation. Keep changes focused on the agreed problem.

## Clean-room rule

All code is written independently from the analysis of files for
interoperability. Do not add vendor code, SDKs, SDK internals, headers or
binaries. Do not add Tekla Structures models or other Tekla files, customer
data, or names, paths, sizes, counts, GUIDs or other details of private
sample files to the repository, including tests, comments and
documentation. Test inputs are built synthetically in the tests; tests
that need private files read
them from folders named by environment variables and are skipped when
those folders are not set.

Do not put personal data in code, documentation, test data or commit metadata. Use your GitHub noreply address as the commit email.

## Development setup

Install the .NET SDK specified by `global.json`. It currently specifies
10.0.100, allows roll-forward to the latest feature band, and excludes
prerelease SDKs.

From the repository root, run:

```sh
dotnet build TdbIO.slnx -c Release
dotnet test TdbIO.slnx -c Release
```

The library is in `src/TdbIO`, the scene adapter in `src/TdbIO.Scene`, the CLI in
`src/TdbIO.Cli`, and tests in `tests/TdbIO.Tests` and `tests/TdbIO.Scene.Tests`.

Tests that need private inputs are skipped with a message when those
inputs are unavailable:

- `TDBIO_TEST_VECTORS` names the folder of test vectors: `manifest-*.json`
  files that list the vector files with their expected values. The tests
  read the manifests at run time; no vector name is written into the code.
- `TDBIO_TEST_FILES` names a folder of Tekla Structures files. The tests
  search it recursively, a few folder levels deep, and pick files by their
  extension only, never by name. They assert only properties that hold
  for every file. A `test_files` folder in an ancestor of the test binary
  is also searched and is ignored by git.

The repository ships no Tekla Structures files.

## Library boundaries

The native reader, the decoded object model and the JSON output follow the
Tekla Structures file model and live in the engine (`src/TdbIO`). The existing IFC
exporter and its public entry points live in `src/TdbIO/Compatibility/Ifc`.
The regular package carries those entry points in the same assembly and
namespaces. Keep new native operations with the reader or the model.
The unit declared in an IFC file belongs to the IFC exporter.
`Internal/Container` handles bounded input, gzip, file signatures and headers, and the
physical layout of DB1 and DBV@ sections. It reads the DB1 id map and transaction index
and exposes the stored table rows without assembling model objects. `ShapeCatalogArchive` reads the
single-shape `.tsc` container. `CatalogSectionReader` frames the sections shared by the
profile, material and bolt catalogs. The profile, material, bolt and shape readers live in `Internal/Parsing/Catalogs`,
and the catalog documents and records live in `Model/Catalogs`. `ShapeCatalogFiles` links the parsed
shape definitions and geometry by GUID in the supplied catalog order.
The GUID map line reader and the ID range record reader also live in `Internal/Container`.
The identifier documents and lookup APIs live in `Model/Identifiers`.
`Internal/Container/AttributePresetFields` reads text property fields shared by grid and model view presets.
The DB1 table 251 decoder lives in `Internal/Parsing/Views`; the view records and model view preset
document live in `Model/Views`.
The SQLite header, page and record readers live in `Internal/Container`.
`Internal/Parsing/History` reads the Tekla history schema and joins revisions and object actions.
The history object linker resolves saved action identities against DB1 table 1.
The decoded history records live in `Model/History`.
DSTV line framing lives in `Internal/Container/Nc1LineReader`. The block parser
lives in `Internal/Parsing/Dstv` and the decoded NC records in `Model/Dstv`.
The template lexer and block parser live in `Internal/Parsing/Templates`, and their
decoded documents and values in `Model/Templates`. Finished report line and page
framing lives in `Internal/Container/ReportReader`, with the report document in `Model/Reports`.
In `Internal/Parsing`, the model builder assembles the native object graph.
`PartModelReader` resolves part records, source offsets, placement and stored section geometry.
The native DB1 attribute decoders live in `Internal/Parsing/Attributes`.
`ObjectAttributeReader` resolves text and numeric attribute definitions and their source
offsets. `Db1AttributeChoiceReader` resolves numeric choices against the environment schema.
The DBV@ settings and schema decoders live in `Internal/Parsing/Environment`.
The decoded attribute schema lives in `Model/Attributes`.
The DB1 string pool reader in `Internal/Parsing/Strings` assembles complete strings
for the object model, planning tasks and save stamp reads. Its public records live in `Model/Strings`.
`GeometryPointListReader` assembles the stored point-list blocks shared by parts, bolts,
and reinforcement. `BoltModelReader` resolves bolt groups and hole rows, and
`BoltPenetrationReader` pairs the saved penetration spans.
`WeldModelReader` reads weld objects, seam attributes and their shared reference text.
`WeldGeometryReader` links the saved polygon records and uses `WeldSeamPathReader` for continued seams.
`AssemblyModelReader` reads assembly records and resolves their saved numbering.
The numbering decoders live in `Internal/Parsing/Numbering`.
`Db1NumberingReferenceReader` reads numbering associations and historical rows.
`Db2NumberingReader` decodes the saved numbering series from records framed by `Internal/Container/Db2Reader`.
The decoded DB2 numbering series live in `Model/Numbering`.
`AssemblyMembershipLinker` sets assembly, part, bolt, weld and reinforcement memberships.
In `Internal/Parsing/Reinforcement`, `ReinforcementRelationshipReader` links reinforcement hosts
and splice endpoints. The other readers there resolve native definitions, coordinate frames,
paths, modifiers, and generated group records. The algorithms in `Internal/Geometry/Reinforcement`
use decoded model geometry and frames to resolve contours, spacing, bends, and generated bars.
The pour object and unit models live in `Model/Pours`. The model builder, generated
reinforcement reader and modification journal share the type-99 relation decoder in
`Internal/Parsing/Pours` and apply their own row status and transaction rules.
`ModelObjectReader` resolves remaining native objects and stored reinforcement numbering.
`ComponentModelReader` recognizes table 6 connections and supported table 37 macro records, and links their stored inputs.
`ConnectionInputReader` resolves the connection objects, positioning point and secondary object list.
`ModelCoordinateRows` shares the active origin and axis indexes across coordinate readers.
`GridPlaneGeometryReader` resolves saved grid labels, coordinate systems, extents and parent grids.
It joins rectangular grid definitions to their saved placement and members.
`GridPlaneGeometry` resolves the finite perimeter from the saved frame and spans.
The grid and attribute-choice readers use `TableRowIndex.ReadActiveRows` when the public
read requires unexpected row sizes to produce a format error.
Drawing and layout section framing lives in `Internal/Container`. A document shares its
validated section prefix across readers, and validates later sections as requested.
Type 0x23 drawing database framing and GUID trailers live in `DrawingDatabaseReader`.
Both drawing formats use `DrawingRecordReader` to decode paper dimensions, view geometry and
links to text and model objects. Each document supplies the row offsets from its own table framing.
Drawing snapshot headers, commands and bolt-pattern decoding live in `Internal/Parsing/Drawings`.
Drawing documents and decoded records live in `Model/Drawings`.
`Db1DrawingTableReader` handles the model database's drawing table in `Internal/Parsing/Drawings`.
The project, base point, phase and owner record readers live in `Internal/Parsing/Metadata`,
and their public records live in `Model/Metadata`.
The DB1 modification journal and bolt hole snapshot readers live in `Internal/Parsing/Modifications`,
with public records in `Model/Modifications`. The journal uses the snapshot reader to find its grouped rows.
The linked ID list layout shared by references and reinforcement is read in `Internal/Parsing`.
`ComponentOwnership` resolves the native parent chains used for component visibility.
`GeometryOperationLinker` resolves the solid operands and plane operations from
the active DB1 relationship rows. `ProfileCatalogOutlineReader` indexes the section contours
decoded from the profile catalog rows.
The Task Manager decoders for DB1 records, the working calendar, and XML catalog
inputs live in `Internal/Parsing/Planning`. The decoded tasks, scenarios,
dependencies, catalogs, and calendar calculations live in `Model/Planning`.
`TeklaModel` selects tasks and their saved links. `Db1TaskHierarchy` resolves the tree from those links.
Native JSON and scene export consume the planning model APIs.

The model entities and their geometry value types live under `src/TdbIO/Model`.
`TeklaModel` owns the object collections and lookup API. The database documents and
their raw row decoders live at the engine root.
The geometry readers interpret stored geometry and placement. In `Internal/Geometry`,
`PolybeamPathReader` reconstructs the stored reference path and `RectangularPolybeamGeometryReader`
resolves the placed rectangular section boundaries and end fittings. `FlaredFootingReader`
resolves the six-sided stock contour and its placement. `CenteredPlateReader` resolves the positioned
midplane and supported corner treatments of plate contours. `BentPlateReader`, `CutPrismReader`,
and `PlateThroughCutReader` resolve the supported bent forms and cutting boundaries.
`ProfileCatalogSections` verifies the stored dimensions of supported fixed profiles, and
`CatalogOutlineMemberReader` places a decoded outline in the member frame.
`ParametricSectionReader` decodes dimensions and positioning.
`StraightMemberFrameReader` resolves straight section frames and `SectionEndFittingReader` places fitted ends.
In `Internal/Geometry/Bolts`, `BoltReferenceFrameReader` selects confirmed base or split-plate
passages and resolves openings against the corresponding endpoint faces.
Table 119 is decoded through `PositioningRow` before placement rules interpret the stored fields.
`TrimBimObjectPlacement` composes the stored object and local geometry placements for
TrimBIM meshes and curve sets. The scene adapter selects its coordinate scale and
converts the resolved placement to an IOScene transform.
Reference DB1 and property unit readers live in `Internal/Parsing/References`.
Legacy reference table detection and record framing live in `Internal/Container/LegacyReferenceCacheReader`.
The typed decoders for those tables live in `Internal/Parsing/References/Legacy`.
Geometry derived from decoded reference meshes, such as matching custom extrusion end profiles,
lives in `Internal/Geometry/References`.
The reference metadata, legacy cache documents, and TrimBIM documents live in `Model/References`.
`Internal/Container/TrimBimContainerReader` validates the TRB8 header, FlatBuffer tables, vectors, and strings.
`Db1ReferenceModel` resolves a linked model's saved origin and scaled directions.
The adapter converts the origin to metres and places the cached geometry in the scene.
`ReferenceModelRow` decodes table 55 for both the current model and the resolved
time references in the modification journal.
`Internal/Json` serializes the native model. Native object group and representation
rules evaluate against `ModelObject`. Saved view type switches use native component
ownership. `Internal/Container/AttributeTextReader` frames the group and representation text blocks.
Their readers and filter compiler live in `Internal/Parsing/Views`. Their public documents,
appearance evaluator and class palette live in `Model/Views`.
`ModelViewRow` resolves display axes and the work area with saved view
depth. The scene adapter selects the display types for its geometry, supplies
default colors, and builds a scene camera from the native view.
The native filter compiler resolves template material types from an optional material
catalog. The CLI locates the local catalog and attribute files for the scene adapter.

`TdbIO.Scene` converts the model into an IOScene document and uses only the
public API of `TdbIO`. No engine project references an IOScene type or
another IOExtend package, and the engine grants the adapter no access to its
internals.

The scene adapter and the legacy IFC exporter compile the same proxy profile
dimension estimate from `src/Export`. Each exporter applies its own units.
The native engine build excludes this presentation code.

CI runs the engine tests and the scene adapter tests against the native
engine. This mode uses a separate artifact path to preserve the regular
build. Both test modes check the library API they receive. Tests of the CLI,
HTML viewer and IFC export run in the regular suite. The CLI tests use the built tool assembly.

```sh
dotnet test tests/TdbIO.Tests/TdbIO.Tests.csproj -c Release -p:BuildNativeCoreOnly=true --artifacts-path ./artifacts/native-core-check
dotnet test tests/TdbIO.Scene.Tests/TdbIO.Scene.Tests.csproj -c Release -p:BuildNativeCoreOnly=true --artifacts-path ./artifacts/native-core-check
```

`dotnet pack` compares the public API of both target frameworks with the
last published release (`PackageValidationBaselineVersion`), so a change
that breaks a consumer fails the pack. Use a narrowly scoped APICompat
suppression for an intended removal and document it under "Breaking" in
`CHANGELOG.md`.

## Code conventions

- Follow the surrounding code and repository formatting settings.
- Keep nullable reference types enabled.
- Warnings are treated as errors in `src` and `tests`.
- Write short English comments that explain why.
- Document public APIs with XML documentation comments.
- Keep everything that is not part of the supported surface internal in
  `TdbIO.Internal`.
- Do not write console output from the library. Report problems as
  exceptions, and values that are kept despite a mismatch as warnings.
- Treat every file as untrusted input: bound every read and size, and
  report malformed data with `InvalidDataException` and its offset.
- Describe only what the code does. A public property for a value whose meaning
  is not known is named by its byte offset, as `Db1Document.IdMapField65`, and
  documented as raw. A value whose role the files confirm gets a role name. A
  value without a property of its own stays in the raw bytes that the type
  gives, as `DbvDocument.Payload`.

## Validating output

Command line output must not change unintentionally.

Before changing reading behavior, run `tdbio info`, `tdbio tables` and
`tdbio text` on the same input files with the existing code and keep the
results outside the repository. Run them again after the change and
compare the before and after outputs. Investigate differences and explain
intentional changes in the pull request, without naming private files or
quoting their content.

Export outputs must not change unintentionally either. Before changing the
object model, an exporter or the scene adapter, export the same input files
with the existing code (`tdbio export` as JSON, scene JSON and IFC) and keep
the results outside the repository. Export them again after the change with
the same options and compare. An IFC file holds the export time and random
identifiers of its spatial structure, so compare it with those values
replaced; JSON and scene JSON must be equal byte for byte.

## Pull requests

Include:

- A description of the problem and the change.
- Tests for behavior changes, including relevant errors and edge cases.
- The build and test commands run, their results, and any skipped checks.
- Before and after output comparison results when reading or an export is affected.

Do not add Tekla Structures models, customer data, vendor code, or
binaries to the repository. Keep private test files outside version
control.

Write commit messages in the imperative mood, for example,
"Reject gzip files with a second member".

## Releases

Push a tag matching the package version, such as `v0.1.0`, to run `release.yml`.
The workflow builds and tests the solution, publishes the NuGet packages through Trusted Publishing,
and checks that all three packages and their symbols are downloadable before publishing the GitHub release with packages,
symbols, source and checksums. The release notes are the section of `CHANGELOG.md` for the version, so add that section before the tag.
If publication fails partway through, rerun the failed workflow for the same tag.
The workflow skips package versions that NuGet.org already accepted and resumes the GitHub release if it exists.
Symbol packages are pushed separately, so a rerun also delivers symbols whose first upload failed.
A rerun uses the workflow and scripts of the tagged commit.
Run `pwsh -NoProfile -File tests/ReleaseWorkflow.Tests.ps1` to check the publication order and retry
paths with local stand-ins for NuGet and GitHub. The Windows CI job runs the same check.
After editing a workflow file, also lint it with [actionlint](https://github.com/rhysd/actionlint): `actionlint .github/workflows/*.yml`.
The NuGet policy must name this repository (`IOExtend/TdbIO`), `release.yml`, the configured NuGet profile and the `TdbIO*` package pattern.
The repository variable `NUGET_USER` must hold the name of that NuGet profile; the workflow reads it for the Trusted Publishing login.

## Licensing contributions

Contributions are licensed under the MIT license. By submitting a
contribution, you confirm that you have the right to contribute it under
that license.

## Questions

Ask questions in GitHub Discussions or repository issues.
