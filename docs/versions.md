---
title: Tekla Structures versions and format variations
---

# Tekla Structures versions and format variations

This document records the database and file format characteristics across multiple Tekla Structures versions, from Tekla Structures 2021 through Tekla Structures 2026.0, based on inspection of model databases (`.db1`, `.db2`), table sections, text sections, and container headers.

## Tested versions

| Tekla Structures release | Version tag in header | Stream and section characteristics |
| ------------------------ | --------------------- | ---------------------------------- |
| 2021                     | `9.08`                | Multi-member gzip; multi-baseline pre-area |
| 2022                     | `9.21`                | Multi-member gzip; dual-C9 pre-area |
| 2024                     | `9.52`                | Multi-member gzip; dual-C9 pre-area |
| 2025 / 2026 early        | `9.60`                | Multi-member or single-member gzip; dual-C9 pre-area |
| 2026.0                   | `9.65`                | Multi-member or single-member gzip; dual-C9 pre-area |
| 2026.0 current           | `9.66`                | Multi-member or single-member gzip; dual-C9 pre-area |

## Container format

### Model container header (49 bytes)

Across all versions from `9.08` to `9.66`, the container header follows an identical 49-byte (0x31) fixed ASCII layout:

- `0x00..0x05` (6 bytes): Magic string `Xsteel`.
- `0x06` (1 byte): File type byte:
  - `0x85` for model databases (`.db1`, `xslib.db1`).
  - `0x80` for model records (`.db2`, `xslib.db2`).
- `0x07` (1 byte): Separator space (`0x20`).
- `0x08..0x0B` (4 bytes): Version formatted as `%5.2f` (e.g. `9.08`, `9.21`, `9.52`, `9.60`, `9.65`, `9.66`).
- `0x0C` (1 byte): Separator space (`0x20`).
- `0x0D..0x30` (36 bytes): Model GUID formatted as lowercase hyphenated UUID (`8-4-4-4-12`).

### Drawing container header

Drawing files (`.dg`) use type byte `0x20` and share the first 12 bytes of the model container header through the
version field. In version 9.52 a little-endian entry count starts at offset 12. Each entry consists of a
little-endian 32-bit identifier and one flag byte. The count gives the entries with flag `0x04`. An additional
entry with flag zero ends the list.

The drawing content starts with `00 00 00 80 00 00 00`. Each subsequent section starts with a
little-endian 32-bit row count and 32-bit body size. Each row has flag `0x04` followed by its body.
Sections with a count of zero end immediately after their header. The rows of one section run directly
into the next header or the end of the file.

The text chain section is at ordinal 17, counting from zero. Each 45-byte row body starts with four u32
fields for the row ID, next ID, head tag and another stored value. The remaining 29 bytes hold a text
fragment. Tag `0xFFFFFFFF` marks a continuation. A row with a link contributes 27 bytes. A zero link
ends the chain, and the final fragment ends at the first zero byte. Follow the stored IDs to recover
strings in chain order, including XML markup.

View records are in section 4, with a 4740-byte body and row type 260. The u32 values at bytes 5 and 9
from the flag are the record identifier and view number. Two coordinate systems begin at bytes 49 and 169.
Each consists of three XYZ points stored as f64 values, in origin, X-axis point and Y-axis point order.
All nine zero coordinates denote an unspecified system. The planar ranges at bytes 121 and 241 are
four f64 values in minimum X, maximum X, minimum Y and maximum Y order. Four zero values denote
an unspecified range. The stored scale is an f64 at byte 385.

Section 3 contains model object references with 664-byte bodies and row type 259. From the row flag,
the drawing record ID and view number are u32 values at bytes 5 and 9. The model object GUID at
byte 17 has its fields in big-endian order.

Section 6 has 584-byte bodies and row type 264.
Its u32 values at bytes 5 and 9 are the record identifier and the number of its view. Stored links to
mark text chains are u32 values at bytes 409, 413, 417, 429 and 433 from the flag.

The numeric property section is at ordinal 19, counting from zero. Its row body is a u32 identifier, a u32 type
code (0 or 1), an f64 value and a 21-byte name field. The text property section is at ordinal 21. Its row body
is a u32 identifier, u32 type code 2, a 21-byte name field and an 81-byte text field. The names and values
use zero padding within their fields.

Sections 18 and 20 hold links to the numeric and text properties respectively. Each 12-byte body holds three
u32 values for the link ID, property ID and scope. For `gr_cl_view_prop`, a nonzero scope refers to a view
number from section 4. The property value carries the stored preset name.

The width and height are consecutive little-endian f64 values in millimetres. They start at body offset 16
in section 7 and body offset 112 in section 9, with section ordinals counted from zero. Each section has
one row. The size row begins with tag 266 and the duplicate row begins with tag 269.

### Xsteel type 0x23 drawing databases

These gzip-wrapped drawing files begin with `Xsteel# 9.52`. The little-endian marker
`0xDBCEC0BC` is at byte 16, and the first table starts at byte 76.
A table starts with marker `0xDBCEC066`, the u32 row body width, the u32 descriptor count,
and that many u32 descriptors. Each row starts with flag `0x04` and contains the body
followed by two pairs of a little-endian u32 and a 16-byte GUID in .NET byte order.
The stride is the body width plus 41 bytes. A zero flag ends the table.

Model object references, views, mark text links, view shortening intervals and view
placement links use the same body layouts as type 0x20, in zero-based tables 5, 6, 8, 10
and 47, respectively. Type 259 model object GUIDs
are stored in network byte order inside the body.
Drawing dimensions in millimetres are the same paired f64 fields described above, in tables 9 and 11.
Table 19 uses the drawing text-row body with linked fragments and NUL-terminated final fragments.
Tables 20 and 22 hold numeric and text property links. Their properties are in tables 21
and 23. Their body layouts match those of the type 0x20 property rows. A nonzero scope
in a `gr_cl_view_prop` link names a view in table 6.
Table 27 uses the drawing object index layout. Its first three u32 fields are the type code,
object identifier and view number.
Table 18 holds drawing object associations. Code 311 links a source drawing object to a
mark position in table 34. Codes 264, 100010 and 100011 relate drawing object IDs to model GUIDs.
Table 30 holds model object GUIDs with text head IDs. Table 38 holds plane label references
and their coordinate pairs. Both tables use the text chains in table 19.
The meaning of the two trailer integers remains unspecified.
Dimension and dimension set rows use the same body layouts as type 0x20, in tables
3 and 4 respectively. Table 29 holds dimension model object links, tables 31 and 32
have the full-width and compact reference layouts, and table 37 holds dimension set
object references.
Table 12 holds type-273 section marks. Tables 13 and 25 hold type-275 grid records and
type-302 grid lines. These use the type 0x20 record bodies with the type 0x23 row framing.

### Drawing layout files

Layout files (`.lay`) use a raw `Xsteel` header with type byte `0x20` in versions 7.98 and 9.52. The
little-endian count at byte 12 is followed by that many identifier entries with flag `0x04` and
one additional u32 identifier. The first section header directly follows the last identifier.
The section framing is the same as for drawings.

The first section holds the named sizes. Its row body size is 144 in 7.98 and 168 in 9.52. In both
versions, the name starts 13 bytes after the flag and the primary table set identifier is 81 bytes
after the flag. The two size f64 values start at byte 113 in 7.98 and byte 97 in 9.52, counted
from the flag. The second section has 176-byte row bodies. Its table set identifiers and names start
at bytes 5 and 13 from the flag.

The third section contains table records with row body sizes of 572 in 7.98 and 580 in 9.52. From the flag,
the type code, identifier and name start at bytes 1, 5 and 13. The two u32 values starting at byte 269 store
the table-set identifier and the reference to another table. A zero in the second field leaves the reference empty.
In both versions, the scale and the horizontal and vertical anchor offsets are f64 values starting at bytes
281, 289 and 297. The table and reference anchor codes are u32 values at bytes 305 and 309. Table flags are
stored as a u32 at byte 569.

Version 9.52 has two further sections. Options have 160-byte bodies and row type 328. The record identifier,
option identifier and value type code are u32 at bytes 5, 9 and 13 from the row flag. The value slots are
128 bytes of text at byte 17, an i32 at byte 145 and an f64 at byte 153.
The value type codes for the integer, text and floating-point slots are 1, 2 and 3 respectively.
Option identifier 1 uses the integer slot as a drawing-type bit mask.

Frame records have 80-byte bodies and row type 329. From the row flag, the identifier, number, frame type,
enabled field and color code are u32 at bytes 5, 9, 13, 17 and 21. The distances from the left, top, right
and bottom edges are f64 values at bytes 25, 33, 41 and 49.

### Gzip compression: Single-member vs Multi-member streams

A key variation across releases lies in how gzip compression is written to disk:

1. **Multi-member Gzip Streams:**
   - In Tekla Structures 2021 (`9.08`), 2022 (`9.21`), and 2024 (`9.52`), `.db1` files are commonly written as **concatenated multi-member gzip streams** (per RFC 1952).
   - The file contains multiple sequential gzip blocks, each starting with `1F 8B 08 00` and having its own 8-byte trailer (`CRC-32` and `ISIZE`).
   - A trailing 20-byte empty gzip member (`1F 8B 08 00 00 00 00 00 04 0A 03 00 00 00 00 00 00 00 00 00`, ISIZE=0, CRC=0) is frequently appended as a stream terminator/flush block.
2. **Single-member Gzip Streams:**
   - Some models saved in newer versions (such as 2026.0 single-member saves) are packed as a single contiguous gzip member with the declared uncompressed size at the end of the file.

A compliant reader must decompress all members of a multi-member gzip stream sequentially until the end of the file.

## ID Map section

The ID map is located immediately after the 49-byte container header (at byte offset 49).

### Preamble structure

The 28-byte preamble before the entries is structurally uniform across all versions:

- `Offset 49` (u32): Fixed value `1`.
- `Offset 53` (u32): Marker `0xDBCEC0BC`.
- `Offset 57` (u32): Fixed value `0`.
- `Offset 61` (u32): Fixed value `1`.
- `Offset 65` (u32): Flag field `Field65`:
  - `0x10D` (269) with bit `0x100` set, seen in `9.08` (2021), `9.52` (2024), `9.60`, `9.65`, and `9.66`.
  - `0x0D` (13), seen in `9.21` (2022) and some clean exports.
- `Offset 69` (u32): Entry count $N$ (number of entries plus 1).
- `Offset 73` (u32): Domain/schema field `Field73`:
  - In standard metric projects (2021, 2022, 2024, 2026), `Field73` is consistently `431`.
  - In models configured with custom or regional domain numbering environments, `Field73` can contain a larger domain ID (e.g. values exceeding `5000000`).

### Entries and terminator

- Starting at offset 77, $N - 1$ entries of 24 bytes follow:
  - `Sequence` (u32): 1-based permutation index.
  - `Id` (16 bytes): GUID.
  - `Value` (i32): Schema or domain transaction integer.
- Immediately following entry $N - 1$, a trailing u32 `5` terminates the ID map across all versions.

## Text sections

Text sections are 54-byte rows located between the ID map and the table sections:

- Row size: 54 bytes (1 byte marker + 53 bytes body and chain links).
- Logical text reconstruction via row chains (`HeadId`, `HeadTag`, `HeadField13`, `RowIds`) is identical across all versions.
- Save stamps starting with `Save:` (with reversed and ROT13 shifted text containing ISO date/time, user, and workstation metadata) exist in every version tested.

## Pre-Area and First Section Lead

Between the text sections and the first table section, C9 domain baseline records (`0xC9, 0xC0, 0xCE, 0xDB`, each 20 bytes: marker, $R_0$, $R_1$, $R_2$, $R_3$) reside:

1. **Versions 9.21 through 9.66 (2022–2026):**
   - The lead immediately preceding the first section separator (`66 C0 CE DB`) consists of exactly two C9 records of `(0, 1, 0, -1)` (40 bytes total).
2. **Version 9.08 (2021):**
   - The pre-area contains a multi-baseline structure: a C9 record with $R_1 = 2$, followed by an 8-byte pointer/descriptor (`40 7D 3E 02 FF FF FF FF`), followed by a C9 record with $R_1 = 1$ immediately preceding the table section separator.

## Table sections

The internal database engine (LumoDB / DBvirtual) layout is fully consistent from 2021 to 2026:

- **Section structure:**
  - Unkeyed internal sections (indices 0..27).
  - Keyed schema tables (from index 28 onwards), preceded by a 4-byte table key (`Key`).
  - Section separator: `66 C0 CE DB`.
  - Section header: `RowSize` (u32), `DescriptorCount` (u32), and descriptor words.
  - Keyed section closer: `4F 61 BC 00`.
- **Row format:**
  - 1-byte marker: `0x04` for active rows, `0x0C` for deleted or superseded rows.
  - Body: `RowSize` bytes.
  - Trailing integers: Two signed 32-bit little-endian integers (`i32`, 4 bytes each) recording the creation transaction and deletion/superseding transaction IDs. On disk, each row occupies exactly `1 + RowSize + 4 + 4 = RowSize + 9` bytes. Note: While stored as 32-bit integers on disk, the public API exposes these values as 64-bit `long` properties (`CreationTimeId`, `DeletionTimeId`) for range safety and API consistency.
  - Row terminator: `0x00` byte after the last row of the section.
- **Key schema table IDs:**
  - Table 1: `object` (`ObjectRow`, size 72)
  - Table 2: `assembly` (`AssemblyRow`, size 92)
  - Table 3: `coordsys` (`CoordsysRow`, size 40)
  - Table 10: `part` (`PartRow`, size 64)
  - Table 13: `point` (`PointRow`, size 32)
  - Table 16: `relation` (`RelationRow`, size 60)
  - Table 20: `weld` (`WeldingRow`, size 24)
  - Table 38: `num_attr` (`NumAttrRow`, size 24)
  - Table 39: `str_attr` (`StrAttrRow`, size 24)
  - Table 44: `part_attr` (`PartAttrRow`, size 372)
  - Table 46: `welding_attr` (`WeldSeamAttrRow`, size 104)
  - Table 48: `num_attr_attr` (`NumAttrAttrRow`, size 44)
  - Table 49: `str_attr_attr` (`StrAttrAttrRow`, size 120)
  - Table 50: `string_pool` (`StringPoolRow`, size 45)
  - Table 94: `part_numbering` (`PartNumberingRow`, size 68)
  - Table 95: `assembly_numbering` (`AssemblyNumberingRow`, size 76)
  - Table 98: `welding_common_attr` (`WeldCommonAttrRow`, size 116)
  - Table 105: `object_numbering` (`ObjectNumberingRow`, size 12)
  - Table 107: `bolt` (`BoltRow`, size 24)
  - Table 132: `object_modification` (`ObjectModificationRow`, size 20)
  - Table 140: `bolt_hole` (`BoltHoleRow`, size 48)
  - Table 141: `object_phase` (`ObjectPhaseRow`, size 8)
  - Table 142: `bolt_hole_points` (`BoltHolePointsRow`, size 60)

All table sections across all versions walk continuously from the first section to the final byte of the uncompressed file.
