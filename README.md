<p align="center">
  <img src="docs/images/tdbio-banner.png" alt="TdbIO" width="640">
</p>

[![NuGet downloads for all TdbIO packages](https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FIOExtend%2F.github%2Fnuget-stats%2Fdownloads.json&query=%24.totals.TdbIO&label=NuGet%20downloads&style=flat-square&color=22C55E&logo=nuget)](https://github.com/IOExtend/.github/blob/nuget-stats/README.md#tdbio)

TdbIO is a .NET library and command line tool that reads Tekla Structures files directly from disk, without Tekla
Structures. It reads model databases (`.db1`, `.db2` and their `.bak` copies), drawings (`.dg`),
drawing snapshots (`.dg.dpm`), drawing layouts (`.lay`), shape definitions and geometries (`.xml`, `.tez`), DBV@ files, id range and GUID map files,
`history.db`, profile, material and bolt catalogs (`profdb.bin`, `matdb.bin`, `screwdb.db`, `assdb.db`), grid presets (`.grd`, `.rgrd`, `.grdp`),
DSTV NC files (`.nc1`), templates (`.tpl`, `.rpt`) and reports (`.xsr`).

## What it does

- Tells the kind of a file from its content and opens it as a typed, read-only document.
- Unpacks the gzip wrapper of model files and checks it (size, CRC-32), with a cap on the unpacked size.
- Reads the header of model databases, the id map, the text chains and the date of each save stamp.
- Reads revisions and linked object actions from a saved main `history.db` file.
- Reads the header, identifiers, size and named properties of version 9.52 drawing files. Drawing sections
  are also available as raw rows.
- Walks the table sections of model databases and DBV@ files to the last byte. Rows are given as raw bytes, and the
  rows of the most used tables of a model database also as typed values.
- Builds a read-only object model of parts, assemblies, bolts and welds, and reads reinforcement identities, numbering and host links.
- Writes the object model as JSON, or as IFC (IFC2x3 and IFC4) with each part approximated by a box, except supported
  parametric `HI`, `T`, `Z` and `C` profiles and confirmed straight rectangular and circular stock, which are extruded in their resolved placement (without cuts or fittings). Circular solid and hollow stock use analytic IFC swept profiles.
- Turns the object model into an IOScene scene document in metres (`TdbIO.Scene`), which the command line tool also
  writes as a standalone HTML viewer.
- Reads named sizes, table sets, table references and placement in version 7.98 and 9.52 drawing layouts.
- Reads stored layout options and frame records in version 9.52.
- Reads the version 10 profile catalog name index and preserves the raw sections.
- Reads shape catalog definitions and polygon meshes, including face holes and explicit edges, and exposes item shape GUIDs in the model.
- Reads DSTV NC parts, the block tree of templates and the pages of reports.
- Gives every value whose meaning is not known as stored, and reports values that differ from what is expected as
  warnings instead of failing.

## Install

The packages are published on nuget.org.

[![TdbIO on NuGet](https://img.shields.io/nuget/v/TdbIO?label=TdbIO)](https://www.nuget.org/packages/TdbIO) [![TdbIO.Cli on NuGet](https://img.shields.io/nuget/v/TdbIO.Cli?label=TdbIO.Cli)](https://www.nuget.org/packages/TdbIO.Cli)

Install the command line tool:

```sh
dotnet tool install --global TdbIO.Cli
```

Add the library to a .NET project:

```sh
dotnet add package TdbIO
```

The library targets .NET 8 and .NET 10. It uses managed code without package dependencies or native dependencies and
is tested on Windows, Linux and macOS. So that an export never overwrites its input, the command line tool asks the
operating system whether two paths name the same file (symbolic links, junctions, hard links).

[`TdbIO.Scene`](https://www.nuget.org/packages/TdbIO.Scene) converts the object model to an IOScene scene document.
The first release of the adapter is version 0.2.0.

## Command line

Show the kind of a file and its main values:

```sh
tdbio info model.db1
```

```text
kind: Db1
version: 9.99
modelGuid: 0f1e2d3c-4b5a-4968-8778-a1b2c3d4e5f6
idMapEntries: 1
idMapField65: 0xD
idMapField73: 1
textSections: 1
textChains: 2
saveStamps: 1
lastSavedAt: 2026-02-01T10:20:30
warnings: 0
```

List the table sections of a model database or a DBV@ file, one tab-separated line each:

```sh
tdbio tables model.db1
```

```text
ordinal	offset	key	rowSize	descriptors	rows	end
0	0x7D	-	8	1,0	2	0xB4
1	0xB4	42	4	1	1	0xDA
```

List the text chains of a model database. A save stamp shows only its date, because the rest of it can name people or
machines:

```sh
tdbio text model.db1
```

```text
section	headId	rows	length	stamp	savedAt	text
0	1	1	6	false	-	Grid A
0	10	2	42	true	2026-02-01T10:20:30	-
```

Read revisions and linked object actions from the saved history database:

```sh
tdbio history history.db --json
```

Read a DSTV NC file, a template or a report:

```sh
tdbio info part.nc1
tdbio info list.tpl --encoding cp1252
tdbio info list.xsr --json
```

Export decoded Tekla model objects to JSON, Industry Foundation Classes (IFC) or a standalone 3D HTML viewer:

```sh
# Export to Tekla object model JSON
tdbio export model.db1 model.json

# Include saved project information, phases, base points, reference models and planning data
tdbio export model.db1 model.json --project-metadata

# Export to neutral IOScene JSON
tdbio export model.db1 model.scene.json --scene-json

# Include saved external reference caches, or select visibility from one settings file
tdbio export model.db1 model.scene.json --reference-models
tdbio export model.db1 model.html --reference-visibility xs_user.name

# Export TrimBIM objects, properties and geometry
tdbio export reference.trb reference.scene.json --scene-json
tdbio export reference.trb reference.html

# Export to IFC (IFC2x3 / IFC4)
tdbio export model.db1 model.ifc

# Generate an interactive 3D WebGL HTML viewer that works offline
tdbio export model.db1 viewer.html

# Export the views and drawing commands of a snapshot
tdbio export sheet.dg.dpm sheet.json
```

With `--scene-json` and no output path, the CLI streams the scene JSON to standard output.

Every command takes `--json` to write one JSON object instead of text. Warnings go to standard error and do not change
the exit code. The IFC, scene and HTML exports warn on standard error how many parts are drawn as proxy boxes or lack
usable geometry. Scene and HTML also name parts with no usable geometry and those whose box uses the default dimensions.
The outputs above come from small synthetic files; the values are made up. Run `tdbio --help` for the usage, and see
[the command line](docs/cli.md) for every key, column and JSON property.

| Code | Meaning |
| --- | --- |
| 0 | The command finished and its output was written. |
| 1 | The command line is wrong. Two lines on standard error: the problem and `Run 'tdbio --help' for usage.` |
| 2 | The file cannot be used: it is missing or unreadable, not recognised, malformed, over a limit, not supported, or of a kind the command does not handle. One line on standard error, no stack trace. |

## Library

Open a file, then use pattern matching to reach the document of its kind:

```csharp
using System;
using TdbIO;

TdbDocument document = TdbFile.Open("model.db1");
foreach (string warning in document.Warnings)
{
    Console.Error.WriteLine(warning);
}

switch (document)
{
    case Db1Document model:
        Console.WriteLine($"{model.Version} {model.ModelGuid}");
        foreach (TableSection section in model.ReadTables())
        {
            Console.WriteLine($"section {section.Ordinal}: {section.Rows.Count} rows of {section.RowSize} bytes");
        }
        foreach (TextSection texts in model.ReadTextSections())
        {
            foreach (TextChain chain in texts.Chains)
            {
                if (chain.SavedAt is DateTime savedAt)
                {
                    Console.WriteLine($"saved {savedAt:yyyy-MM-dd HH:mm:ss}");
                }
            }
        }
        break;
    case Nc1Document part:
        Console.WriteLine($"{part.Mark} {part.Profile} {part.Length} mm, {part.Blocks.Count} blocks");
        break;
    case TemplateDocument template:
        Console.WriteLine($"{template.Root.Keyword} {template.Root.GetValue("type")?.Text}");
        break;
}
```

A malformed file throws `InvalidDataException` with the byte offset of the problem in its message (for templates,
a character offset in the decoded text); a file that is recognised but not supported throws `NotSupportedException`. The library never writes to the console. Documents are
read-only and hold the unpacked file in memory; table rows are a view over it, so large tables cost no memory per row.

See the [public API](docs/public-api.md) for every type and [dependencies](docs/dependencies.md) for package details.

## Documentation

The documentation site with the API reference is at <https://ioextend.github.io/TdbIO/>. [![Ask DeepWiki](https://deepwiki.com/badge.svg)](https://deepwiki.com/IOExtend/TdbIO) offers an automatically generated overview of the repository.

## Supported files

File detection checks the content. Reports use the `.xsr` extension. Property preset detection checks both the
extension and the property fields.

| Files | Kind | Read | Given raw, not decoded |
| --- | --- | --- | --- |
| `.db1`, `xslib.db1` and their `.bak` copies | `Db1` | Header (version, model GUID), id map, text sections and chains, save stamp dates, table sections and rows, typed rows of the most used tables, the object model (`ReadModel`) | Rows of the other tables, the meaning of section keys, descriptor words and of the two numbers after each row, the id map values, the bytes before the first table section, text bytes from 0x80 |
| `.db2`, `xslib.db2` and their `.bak` copies | `Db2` | Header, records and numbering series labels | Row bytes and the stored series words |
| DBV@ files (gzip data that unpacks to `DBV@`) | `Dbv` | Name, GUID records, number lists, `C9` records, table sections and rows | Most numbers, row bodies |
| `matdb.bin` | `MaterialCatalog` | Version 3 material grades, type codes, aliases, densities, elastic and thermal properties, numeric design properties and their labels | Unclassified record fields and the 320-byte section |
| `screwdb.db` | `BoltCatalog` | Version 3 component standards, dimensions, type codes, weight and six stored numeric parameters | Unclassified record fields |
| `assdb.db` | `BoltAssemblyCatalog` | Version 3 assembly standards, grades, short names and screw, nut and washer references | Unclassified record fields |
| `.idrm` | `IdRanges` | Next free value, ranges | One field of each range |
| `guid.mapper` | `GuidMapper` | GUID pairs | The header line (raw bytes) |
| TrimBIM caches (`.trb`, TRB8) | `TrimBim` | Source object GUIDs, names, classes, descriptions, placements, relationships and geometry | Original cache bytes |
| Older reference cache tables (`layers.tsfodat`, `materials.tsfodat`, `instances.tsfodat`, `foreignobjects.tsfodat`, `hierarchy.tsfodat`, `attributes.tsfodat`, `definitions.tsfodat`, `textures.tsfodat`) | Legacy reference cache documents | Geometry instances, IFC GlobalIds, recognized IFC classes and storeys, object relationships including distribution port connections, labels, materials, property sets, geometry measurements and circular, rectangular, I-section, angle, channel or custom profile extrusions, polygon meshes with holes and UV or normals, layer names, colors and images | Saved layer state code |
| `history.db` | `History` | Header, revisions and linked object actions | Stored times, action codes and time GUIDs |
| `.nc1` (DSTV NC) | `Nc1` | Header fields, geometry, manufacturing data, information entries and comments | Original lines for all blocks, including unrecognized codes |
| `.tpl`, `.rpt` | `Template` | Block tree, properties, strings, numbers, identifiers, tuples | Expressions inside strings are not evaluated |
| `.xsr` | `Report` | Lines and page starts | Columns are not parsed |
| `.grd` | `RectangularGridPreset` | Coordinate expressions, labels, origin, extensions and magnetism settings | Other saved value tokens, including style values |
| `.rgrd` | `RadialGridPreset` | Radius, angle and elevation expressions, labels, origin and magnetism settings | Other saved value tokens, including style values |
| `.grdp` | `GridLinePreset` | Label, depth, extension pairs, magnetism, drawing visibility and their enable switches | Other saved value tokens, including style values |
| `.mvi` | `ModelViewPreset` | Model view name, filter, representation, projection, depth, plane points and selected visibility switches | Other saved property tokens |
| Drawing files (`.dg`) | `Drawing` | `DrawingDocument` | Version 9.52 header, identifier list, size, raw sections, text chains, mark text links, view records and named properties |
| Drawing databases (`.dg`) | `DrawingDatabase` | `DrawingDatabaseDocument` | Xsteel type 0x23, version 9.52 tables, row GUID pairs, text chains, view identifiers and size |
| Drawing layouts (`.lay`) | `DrawingLayout` | `DrawingLayoutDocument` | Version 7.98 and 9.52 header, identifier list, raw sections, named sizes, table sets, table references and placement |
| Drawing snapshots (`.dg.dpm`) | `DrawingSnapshot` | `DrawingSnapshotDocument` | Paper dimensions, views, ordered graphic commands and native JSON |

Values that differ from the ones always seen are kept and reported in `Warnings`.

## Limitations

- Version 0.4.0 is a preview. The API can change before 1.0.
- Reading only. There is no support for writing or changing files.
- Typed rows cover the most used tables of a model database and known `.db2` numbering series. All rows also expose
  their original bytes and offsets. Many section keys, descriptor words and row stamps still have unknown meanings.
- The IFC output uses rectangular proxies for parts without supported, resolved stock geometry. It does not reconstruct cuts, fittings or bolt holes. The scene adapter reconstructs supported
  sections, shapes and cuts and reports parts with approximate or missing geometry. See the
  [scene adapter API](docs/public-api.md#scene-adapter) for the supported geometry.
- The text chains of model databases are given as bytes. The default decoder reads valid ASCII and UTF-8 values as
  such and chooses code page 1251 or 1252 for the remaining values of the file. Use `TdbReadOptions.TextEncoding`
  or the CLI's `--encoding` for a known encoding, including Japanese models saved in code page 932
  (`tdbio export model.db1 --encoding cp932`).
- See the [drawing API](docs/public-api.md#drawing-files) for the supported drawing properties.
- The history reader uses a snapshot of the main SQLite file with the known Tekla schema. Journals and write-ahead
  logs are outside this snapshot.
- Only gzip data with one member, header flags 0 and nothing after the trailer is accepted.
- Templates and reports in UTF-16 are not supported. DSTV NC files must be ASCII with CR LF line breaks.
- A file is read into memory whole. The unpacked size is capped at 1 GiB by default (`TdbReadOptions.MaxUnpackedLength`);
  DSTV NC files, templates and reports are capped at 16 MiB.

## Build from source and tests

Use the .NET SDK selected by `global.json`, which specifies 10.0.100 with `latestFeature` roll-forward.

From the repository root:

```sh
dotnet build TdbIO.slnx -c Release
dotnet test TdbIO.slnx -c Release
```

The tests come in three tiers:

1. Synthetic tests build their input in code and always run.
2. Vector tests read small inputs and expected values from a private folder named by `TDBIO_TEST_VECTORS`.
3. Sample tests read every Tekla Structures file found by extension under the folder named by `TDBIO_TEST_FILES` (or a
   `test_files` folder in an ancestor of the test binary) and check properties that hold for every file.

Tests of tiers 2 and 3 are reported as skipped, with the reason, when their input is missing. The repository includes no
Tekla Structures files. See [test fixtures](docs/test-fixtures.md).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) and the [Code of Conduct](CODE_OF_CONDUCT.md). Release changes are recorded in
[CHANGELOG.md](CHANGELOG.md).

## Security

Report vulnerabilities through GitHub private vulnerability reporting in the repository's Security tab. Do not open
public issues for security vulnerabilities. See [SECURITY.md](SECURITY.md).

## License and trademarks

TdbIO is licensed under the [MIT License](LICENSE). Copyright holder: mahach666.

TdbIO is not affiliated with, endorsed by or sponsored by Trimble. Tekla Structures is a trademark of Trimble Inc. (or
its affiliates).

The file formats are read by analysing files for interoperability. No Tekla code or binaries are included.
