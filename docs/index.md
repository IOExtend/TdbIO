---
title: TdbIO
---

# TdbIO

TdbIO is a .NET library and command line tool that reads Tekla Structures files directly from disk, without Tekla
Structures. It reads model databases (`.db1`, `.db2` and their `.bak` copies), drawings (`.dg`), drawing layouts
(`.lay`), DBV@ files, id range and GUID map files, `history.db`, DSTV NC files (`.nc1`), templates (`.tpl`, `.rpt`)
and reports (`.xsr`).

- Tells the kind of a file from its content and opens it as a typed, read-only document.
- Reads the header of model databases, the id map, the text chains and the date of each save stamp.
- Reads the header, identifier list, size, raw sections and named properties of version 9.52 drawing files.
- Walks the table sections of model databases and DBV@ files to the last byte. Rows are given as raw bytes, and the
  rows of the most used tables of a model database also as typed values.
- Builds a read-only object model of a model database (parts, assemblies, bolts, welds) and writes it as JSON or IFC.
- Reads named sizes, table sets, table references and placement in version 7.98 and 9.52 drawing layouts.
- Joins stored text chains in version 9.52 drawings, including embedded XML.
- Reads view records and mark text links in version 9.52 drawings.
- Reads stored layout options and frame records in version 9.52.
- Reads DSTV NC parts, the block tree of templates and the pages of reports.
- Gives every value whose meaning is not known as stored, and reports unexpected values as warnings.

The library targets .NET 8 and .NET 10, has no package dependencies and never writes to the console. Version 0.2.0
adds the object model, its exports and the `TdbIO.Scene` adapter. Part geometry is approximated by boxes; see the limitations of the [README](https://github.com/IOExtend/TdbIO#limitations).

## Where to go next

- [Getting started](getting-started.md): install the tool or the package and read a first file.
- [Command line and exit codes](cli.md): the `tdbio` commands and their output.
- [Public API](public-api.md): every public type, the exceptions, the warnings and the limits.
- [Dependencies](dependencies.md): the runtime libraries and packages used.
- [Private test fixtures](test-fixtures.md): the three test tiers and how to run them.
- [API reference](api/TdbIO.yml): every public type, generated from the XML documentation.
- [Source on GitHub](https://github.com/IOExtend/TdbIO).

TdbIO is not affiliated with, endorsed by or sponsored by Trimble. Tekla Structures is a trademark of Trimble Inc. (or
its affiliates).

The file formats are read by analysing files for interoperability. No Tekla code or binaries are included.
