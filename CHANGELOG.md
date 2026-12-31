# Changelog

All notable changes are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/)
and the project follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html); versions before 1.0 may change the
API between minor releases.

## [Unreleased]

### Added

- Expose stored bolt standard, point count, nominal diameter, hole tolerance and configured round hole diameter in scene properties without changing geometry.

### Fixed

- Preserve finite numeric attributes on bolts and welds in scenes and avoid single-precision noise in bolt dimension labels.

- Preserve resolved nested assembly membership in IFC2x3 and IFC4: direct subassemblies and parts share their parent's aggregation relationship, and only root assemblies are contained in the storey. Unresolved parents remain roots. Child placements refer to their aggregate parent so moving an assembly also moves its nested assemblies and parts without changing their initial world geometry. Duplicate assembly and part IDs use the canonical rows returned by the model lookups; duplicate parts are handled even when assembly export is disabled.
- Keep one scene element for each resolved assembly and part ID, using the same canonical rows as IFC export and preserving the resolved hierarchy and subassembly counts.

## [0.6.0] - 2026-12-29

### Added

- Export supported straight solid and hollow circular stock as analytic IFC swept solids at their resolved placement.
  Unconfirmed or subprecision sections retain the rectangular proxy. Cuts and fittings are not reconstructed.

- Export confirmed straight rectangular stock in its decoded position to IFC instead of an axis-centred proxy.
  Cuts, fittings and bolt holes are not reconstructed by the IFC exporter.

### Fixed

- TrimBIM and legacy reference arcs use a 0.5 mm chord-error target in placed scene metres, accounting for shared reference placements and retaining the 720-segment cap for very large arcs.
- Deterministic GlobalIds of negative element IDs are the same under every regional setting; some cultures wrote the minus sign differently and changed the ID.
- TrimBIM scene exports preserve the saved geometry layer names on objects with polygon mesh or curve set instances.
- Scene exports format the part length display text consistently across regional settings.
- Scene exports leave `SceneModel.CreatedAt` null for DB1 models instead of the conversion time, so repeated exports of the same model produce identical Scene JSON.

## [0.5.0] - 2026-12-19

### Added

- Build cross sections from parametric `HIh-s-t*b`, `HIh-s-t1*b1-t2*b2`, `Th-s-t-b`, `Zh*b*t` and `Ch*b*t` profile
  names with `ModelParametricProfile.TryParse` and expose them on straight parts as `ModelPart.ParametricProfile`.
- Resolve the placed extrusion of these profiles with `ModelPart.ResolveParametricProfileMemberGeometry()` when the
  saved origin confirms the positioning. The scene, HTML and IFC exports extrude them instead of drawing proxy boxes,
  and `TdbSceneResult.ParametricProfileCount` counts them.
- The CLI accepts `--` before positional paths, so file names starting with a hyphen do not look like options.

### Fixed

- IFC exports write characters outside the Basic Multilingual Plane, such as emoji, as one `\X4\` code each instead
  of a UTF-16 surrogate pair inside `\X2\`, which ISO 10303-21 defines for 16-bit characters only.
- IFC export preserves user-defined values whose names collide with another property in the same set.
  Built-in and noncolliding property names stay unchanged.

## [0.4.0] - 2026-12-07

### Added

- Read Xsteel type 0x23 drawing databases with `DrawingDatabaseDocument`, including table rows,
  their GUID trailers, text chains, paper dimensions, view geometry, the object index, named properties, view presets,
  and links to text and model objects.
  Read its mark positions, model object associations, and model and plane label references.
  Read dimension geometry, dimension sets and stored links to model objects.
  Read section marks, grids and grid lines with their saved view and label links.
  The CLI reports their tables.
- Read saved Task Manager scenarios and their active task links, including scenarios without tasks.
- Expose the saved Task Manager scenario name attribute independently of membership and include it in native planning JSON.
- Read saved planned and actual dates of objects assigned to a Task Manager task using its work type catalog.
- Read the saved Task Manager report properties and unit labels from WorkTypeProperties.xml.
- Read the stored axis and diameter of approximate ZKit mesh envelopes and retain unparsed trailers.
- Read the two polygon edge groups and their associated normal indices in older ZKit reference meshes.
- Resolve hierarchy and spatial parents of reference objects in the native reader.
- Recover incomplete legacy meshes from matching ZKit triangles when the saved topology adds missing surface area.
- Use validated tessellation for reference faces with holes when Clipper cannot reproduce the saved contour.
- Read placed triangles, lines and axis paths from older ZKit reference caches. Use them if the definition and instance tables are incomplete.
- Recognize reinforcing bars, reinforcing meshes and grids in older reference objects. Report a shared saved envelope diameter for axis-only geometry.
- Show saved axes for external reference objects that have no other renderable geometry in an older cache.
- Match saved reference grid axes to placed line definitions in the native reader.
- Read diagonal support planes saved in older reference object records.
- Recover IFC GlobalIds from the attribute table of older reference caches.
- Read volumes, volume centroids and axis-aligned bounds centers saved in older reference object records.
- Read oriented bounds from older reference caches and include their saved dimensions in scene properties.
- Read labeled straight grid axes from older reference caches and include matching axes in scene and HTML exports.
- Read the saved IFC project origin and map conversion in older reference caches and show them on the reference scene root.
- Read custom profile names and extrusion frames from older reference caches and expose them as scene properties.
- Recover custom extrusion profiles and holes where the two saved mesh end faces agree.
- Read nominal channel extrusion dimensions and placement from older reference caches and expose them as scene properties.
- Read I-section and angle extrusion placements, section dimensions and root radii from older reference caches.
- Read saved rectangular extrusion placements and nominal profile sizes from older reference caches.
- Read saved solid circular extrusion placements and profile sizes from older reference caches, keeping the saved mesh for cut ends.
- Read saved circular hollow extrusion placements and profile dimensions from older reference caches and show them in scene properties.
- Read stored surface area, volume, center of gravity and solid status from older reference caches and export them with scene properties.
- Read IFC distribution port attachments and connections from older reference caches and show them in scene properties.
- Restore recognized IFC classes, storey elevations and spatial containment in scenes from older reference caches.
- Read saved property sets from older reference caches and export typed values using the IFC project's declared units.
- Read saved object material names from older reference caches and show them in scene metadata.
- Show saved object names, descriptions and object type text from older reference caches.
- Restore the saved object hierarchy and group memberships when exporting references from older caches.
- Read saved IFC GlobalIds from older reference caches and link each insertion to its own Tekla object identities.
- Read saved double-precision curve sets from older reference caches and export their curve-only lines, points and arcs.
- Reconstruct polygon meshes with holes, UVs, normals and embedded images from older reference caches when a current TRB8 cache is absent.
- Read older reference cache layer names, material colors and geometry instance placements from `.tsfodat` files.
- Read saved import messages, class counts, ZKit primitive totals and bounds from older reference cache diagnostics tables.
- Read saved polygonal solids with their owner keys, exterior contours and holes from older reference caches.
- Read named TrimBIM layers on polygon mesh and curve set instances and list stored layer names in `tdbio info`.
- Read saved bounding spheres for supported DWG objects in TrimBIM caches.
- Show saved Tekla object GUIDs on linked IFC elements when the identity matches within one insertion.
- Resolve reference model journal links to stored child identities and child events.
- Link saved reference object identities to their owning reference model insertions.
- Expose saved reference model axes written with a placement update in the DB1 modification journal.
- Resolve saved reference model updates in the DB1 modification journal when the event matches the updated row.
- Resolve saved Task Manager hierarchy and sibling order in the native model.
- Render supported solid round quarter bends and their narrower incoming extensions. Accept verified additional round bar prefixes for DB1 reads.
- Reconstruct positioned contour plates whose straight corner chamfer crosses a neighbouring side.
- Read single-shape Tekla `.tsc` archives for shape catalogs and scene or HTML exports.
- Reconstruct supported rectangular pile caps and square strip footings from native section and positioning records.
- Search multiple shape catalog folders in priority order for scene and HTML exports.
- Resolve supported MC channels with sloped flanges and circular root fillets from the profile catalog.
- Reconstruct supported straight PCTRI footing profiles as six-sided solids in native JSON and scene export.
- Reconstruct centered slotted bolt openings with one nonzero allowance on supported plates and straight sections.
- Read and place supported fixed angle and wide-flange sections from the US Imperial profile catalog.
- Expose the default Tekla class palette in the native API for parts and reinforcement.
- Expose stored special hole selections and their linked X/Y allowances on native bolt groups.
- Read the saved RebarSet class independently of the geometry layout.
- Read the saved depth, start and end offsets of RebarSets.
- Reconstruct supported straight RebarSet bars from extended records with saved offsets.
- Scene exports subtract supported round bolt holes from straight-edged centered plate meshes using the paired rims on both faces.
- Scene exports also cut confirmed round bolt openings through supported planar face pairs on straight section meshes, including separate flange passages.
- Catalog I-section meshes include paired round openings that cross the flange root fillets and clear the web.
- Intersecting round bolt passages normal to the same planar face pair can share one opening boundary in section meshes.
- Scene exports cut circular oversized holes from legacy bolt groups whose stored boundaries all carry the oversized tag.
- Read native bolt, bolt assembly, material and shape catalogs, including saved catalog properties.
- Read saved model view presets and apply a selected view's object representation during scene export.
- Read the saved shortening gap in layout 0x78 drawing snapshots.
- Stream scene JSON to standard output.

### Fixed

- Decode the object GUIDs in `history.db` in network byte order so they match DB1 object identities.
- Decode Japanese text values using code page 932 when the saved encoding calls for it.
- Identify IFC mechanical fasteners in older reference caches from their saved occurrence properties.
- Retain metadata and report missing geometry for sharp bent plates whose inner miter overruns the outgoing leg.
- Reconstruct supported contour plates with signed depth offsets or small normal residuals confirmed by stored reference points.
- Close near-coincident contour cuts on layered solids without leaving thin strips along the stock boundary.
- Triangulate separate cut cap surfaces independently so their contours do not stall scene export.
- Read rounded polybeam paths when the stored corner repeats the radius in both parameters.
- Preserve planar round bolt openings when nearby holes have already changed the face triangulation.
- Recover confirmed planar bolt openings when a prior solid cut has rounded the surrounding face vertices.
- Preserve round bolt openings centered on face seams and retain cap edge subdivisions after triangulation.
- Restore drilled openings shortened by a solid cut and retry failed opening patches on a finer clipping grid.

## [0.3.0] - 2026-12-05

### Added

- Native reinforcement bars, groups, meshes and RebarSets expose their stored class in the model and JSON. Generated groups expose the inherited class when their modifier links are resolved. Scene JSON and HTML apply the class palette to supported geometry.

- Scene JSON and HTML exports can display model parts at 50% opacity to show reinforcement through them.

- The DB1 transaction index resolves its id-map references, including the ordered tail and the final step entry when it records the initial TimeId.
- The DB1 transaction index exposes the size before rounding for the final TimeId allocation and supported earlier allocations.

- The native API reads saved DB1 model views with their names, view and display axes, depths and work areas.
- Scene JSON and HTML can include named DB1 views with their stored projection. HTML restores their clipping bounds when selected.
- The native model view reader exposes the saved object group filter and representation names.
- DB1 reads supported straight weld references and separate seam spans in model coordinates. Native JSON publishes their endpoints and scene exports draw the saved spans as lines.
- DB1 resolves the saved seam sizes, weld type codes, common direction and reference text. Native JSON and scene properties expose the decoded parameters.
- Native weld geometry includes supported two- and three-point seam paths. Scene JSON and HTML draw the individual segments.
- Native DB1 models, JSON and IOScene include the saved subassembly hierarchy. HTML shows enclosing assemblies in the element properties.
- The native model and JSON expose supported connections and macro components with their saved inputs and placements. HTML uses their ownership links when restoring viewpoint visibility.
- Native bolt geometry exposes round hole rims on supported planar base and split-plate faces. Scene JSON and HTML draw those rims with the confirmed bolt axes.
- The native model resolves the filled outer sweep and trimming planes of supported round polybeam cutting operands.
- The scene subtracts supported bent round channels with planar openings and blind ends.
- The scene resolves supported finite rectangular, round and catalog I-section tools and subtracts them from reconstructed solids.
- The native reader opens Tekla object group files and preserves their ordered filter rules. CLI info reports both rule counts.
- Saved HTML viewpoints apply supported local Tekla view filters alongside the stored object-type switches.
- The native reader exposes Tekla object representation files. Scene exports apply supported custom RGB rules when the saved views share one local representation.

### Changed

- Separate DB1 record decoding, relationship linking and model construction. CI builds and tests the native engine with the scene adapter independently of IFC compatibility.
- The legacy IFC source lives in `src/TdbIO/Compatibility/Ifc`. The native-only build excludes the compatibility folder, and the regular package carries the same IFC API.

### Fixed

- Straight two-bar reinforcement groups with a centered reference path use both stored lateral stations.
- Radial hooked reinforcement groups include the final station next to the straight continuation.
- Plane cuts of centered plates use the stored circular edges to locate crossings on both faces.
- Shallow contour cuts in horizontal centered plates use the resolved operand geometry regardless of its profile name.
- Tapered pockets remain visible when the first triangulation of their shared clipped face fails.
- The scene closes round cuts across fitted ends and uses both endpoints of confirmed bolt passages.

- DB1 resolves the parts joined by each weld from the saved relationship rows. Parts and native JSON include the corresponding weld links.
- DB1 table and text section readers skip the validated id map before looking for section markers.
- DB1 reads each part's class from its stored text. Scene JSON and HTML use the Tekla class palette, including its cycle for classes above 14.

## [0.2.0] - 2026-12-05

### Added

- `TableSection.Key` and `TableSection.Descriptors`: the key before a section and its descriptor words, as stored.
  `TableRow.A` and `TableRow.B`: the two numbers after the body of a row.
- Typed decoders for the rows of the most used tables of a model database, next to the raw bytes (`ObjectRow`,
  `AssemblyRow`, `PartRow`, `PointRow` and others; `TableRow.AsPart()`, `TableSection.AsParts()`).
- `Db1Document.ReadModel()`: a read-only object model (`TeklaModel`) of assemblies, parts, bolts, welds, their points and
  their attributes.
- JSON output of the object model: `TeklaModel.ToJson()` and `WriteJson`, and `tdbio export model.db1 model.json`.
- IFC output of the object model: `TeklaModel.ToIfc()` and `WriteIfc` with `TeklaIfcExportOptions` (IFC2x3 and IFC4),
  and `tdbio export model.db1 model.ifc`. Each straight part is approximated by a box; a part whose end points are less
  than 0.001 mm apart gets no body.
- The `TdbIO.Scene` package: `TdbSceneReader` turns the object model into an IOScene scene document in metres, and
  `tdbio export model.db1 model.scene.json --scene-json` writes it.
- A standalone HTML viewer of the scene: `tdbio export model.db1 viewer.html`.
- `TableRow.TextEncoding` and `Decode(ReadOnlySpan<byte>, Encoding)` on the decoded row types with text: the text values
  of table rows can be read in a given encoding. `TdbReadOptions.TextEncoding` now applies to them too.
- `DrawingRow`, the typed decoder of the drawing table (table 27, size 256), with the mark, file name, type name and
  the save times of a drawing. `Db1Document.ReadDrawings()` gives the drawings of a model database without the deleted
  and superseded rows, and the `AsDrawings()` bulk decoder decodes every row of a section. `tdbio info` prints the
  number of drawings as `drawings`, or warns why it cannot count them.
- Tests of the adapter in `TdbIO.Scene.Tests`, and test runs on Linux and macOS in CI.
- `docs/versions.md`: differences between Tekla Structures versions.
- Geometry diagnostics of the scene adapter: `TdbSceneResult.GeometryDiagnostics` (`TdbGeometryDiagnostic`) reports
  the parts whose proxy box has the default dimensions of 150 mm × 150 mm, because none were read from the profile
  name, and the parts without a usable geometry; `TdbSceneResult.PartCount` counts the parts. The IFC, scene JSON and
  HTML exports of `tdbio` warn on standard error how many parts are rectangular proxy boxes, and the last two also list
  the findings. The warnings are not part of the exported data.
- `DbvDocument.DomainId`, `Generation`, `BaseOffset`, `CurrentOffset` and `LastEventOffset`: names for `Prologue[1]`,
  `ListHeader[3]` and the byte offsets of the domain events.

- DSTV NC headers expose typed geometry and cut-angle fields, four piece text slots and an optional second length.
- DSTV NC exterior contours and basic hole blocks expose typed entries with face and dimension references.
- DSTV NC can decode interior contours on request and read contour entries with omitted preparation pairs or compact coordinates.
- DSTV NC hole rows support optional operation codes, depths, dimensions and angles, including compact encodings.
- DSTV NC reads additional plane definitions and keeps each numbered geometry block bound to the definition in effect.
- DSTV NC exposes powder and punch marking contours on standard faces and additional planes.
- DSTV NC reads text marks with positioning, angle, height, mode and the original text.
- DSTV NC decodes the exterior and interior cross-section contours of user-defined profiles.
- DSTV NC reads bending axes, signed angles and optional bend radii from `KA` blocks.
- DSTV NC reads section cut planes, length tolerance ranges and camber points from `SC`, `TO` and `UE`.
- DSTV NC reads `IN` information entries and preserves comments before, inside and after blocks.

- `Db1Document.ReadTransactionIndex()` reads model TimeId counter steps and their id-map sequence references.
- The model transaction index replays advances and rollbacks into surviving ranges and supports lookup by TimeId.
- `DbvDocument.ReadTransactionSteps()` reads TimeId counter steps and their GUID record indices in DBV@ files.
- `DbvDocument.ReadOptions()` reads the two stored values of recognized Boolean, integer, real and text options.
- `DbvDocument.ReadAttributeSchema()` reads stored attribute definitions, object type assignments and option lists from the environment database.
- `Db1Document.ReadAttributeChoices()` matches stored model attributes to choice labels in a supplied environment schema.
- `Db1Document.ReadAttributeReferences()` reads active attribute associations and recovers names by their stored name code.
- `TeklaModel.GetAttributeReferences(objectId)` looks up the original attribute associations, including repeated names and links without a value row.
- `Db1Document.ReadOwnerRecords()` reads both saved layouts of the owner table.
- `Db1Document.ReadProjectInfo()` reads the saved project information from both supported table 34 layouts.
- `Db1Document.ReadBasePoints()` reads saved model base points and resolves the project base point.
  Each base point converts between global model XYZ and base point coordinates in millimetres.
- The `--project-metadata` option adds saved project information, active phases, base points, reference models and their revisions to native model JSON.
- `Db1Document.ReadReferenceModels()` reads saved external model references with their source paths and model-space placements.
  Saved phase assignments are available from the reader and project metadata JSON.
  `ReadReferenceModelObjectIdentities()` reads saved Tekla GUIDs and IFC GlobalIds of imported reference objects.
- `TrimBimDocument` reads source object GUIDs from TRB8 caches. Saved revisions expose the expected TrimBIM cache path in the API and project metadata JSON.
  The native reader also exposes source object placements and the stored hierarchy.
  `ReadPolygonMeshes()` enumerates mesh-local vertices and polygon contours.
  Hole contours identify their outer contours by index.
  `ReadPolygonMeshInstances()` links polygon meshes to objects and reads their local placements.
  Polygon mesh instances also expose their RGBA color from the saved appearance palette.
  `TrimBimSceneReader` and `tdbio export` convert polygon meshes to IOScene JSON and HTML, preserving holes and shared instances.
  `ReadCurveSets()` and `ReadCurveSetInstances()` expose saved line segments and analytic arcs. Scene and HTML export display them as lines and points.
  Meshes with saved UV coordinates or vertex normals are available in the native reader and scene export. Textured instances retain their embedded images.
  Reference model revisions and the current revision hash are available through the native API.
  Revision metadata includes the saved file name, UTC times, owner identifier and the relative cache path for recognized formats.
  `ReferenceModelVisibility.ReadVisibleGuids()` reads saved per-user reference visibility from `xs_user.*`.
- DB1 scene JSON and HTML can include the current external references from local TrimBIM caches.
- TrimBIM exposes stored object names, class names and descriptions through the native reader and in standalone and linked scenes.
- TrimBIM reads saved property sets, including sets shared across objects, through the native reader and scene adapter.
- TrimBIM scene export uses numeric SI values for measurements with a saved project unit declaration.
- TrimBIM scenes retain assembly hierarchy and group and system membership in direct and linked exports.
- TrimBIM reads saved coordinate references and exposes map conversion metadata in direct and linked scenes.
- TrimBIM scenes expose IFC building storeys as levels and retain spatial assignments in standalone and linked scenes.
- TrimBIM exposes stored importer and converter metadata through the native reader, `tdbio info` and scene exports.
  Repeated placements share converted geometry and visibility can be selected from an explicit user settings file.
  Saved DXF and OBJ revisions also expose their verified cache paths.
- `Db1Document.ReadPhaseDefinitions()` reads the saved phase IDs, numbers, names and comments from the model database.
  Modification events can expose a time reference to one of these phase definitions.
  An edited phase definition can also be linked to its latest saved modification event.
- The native model and JSON expose pour object classes, type names and saved relationship identifiers.
- Pour units expose their reciprocal saved association with pour objects and the linked membership.
- Generated reinforcement members have ID and GUID lookups and expose saved pour assignments in the native model and JSON.
- RebarSet associations expose linked sets and parts in the native model and preserve their saved identifier lists in JSON.
- RebarSet attributes expose the stored name, grade, size and inner bend radius in the native model and JSON.
- The native bolt model exposes the saved point list referenced by the bolt row.
- Parts and bolt groups expose their saved table 119 values through the shared `PositioningRow` decoder.
- The native bolt model exposes the saved standard, nominal diameter and point count from table 108.
- Bolt attributes preserve the raw table 108 values at body offsets 264, 276 and 284.
- Read JSON bolt assembly catalogs (`.bass`) and look up the available screw sizes for a model bolt group.
- Expose bolt penetration spans and pair the saved boundaries of each pass through a part.
- Resolve both boundaries of each part penetration on the bolt group's stored local reference axis.
- Match complete bolt center patterns between model databases and their drawing snapshots.
- Read saved round hole tolerances, report drawn diameters and match supported shifted bolt patterns.
- Resolve a bolt group's model-space frame when its stored penetration boundaries select one orientation.

- The native model and JSON expose reinforcement objects with their stored numbering, host relationships and reference paths.
- Reinforcement groups expose their stored distribution mode, input values and local placement points.
- Reinforcement exposes catalog grade and size. Scene JSON and HTML can draw verified straight single bars from an explicitly supplied `rebar_database.inp`.
- The native reinforcement model and JSON expose stored internal bend radii and hook dimensions.
- The native model reconstructs the centerline of supported U-shaped bars with identical outward semicircular hooks. Scene JSON and HTML draw them when supplied with a reinforcement catalog.
- The native model resolves supported uniform straight reinforcement groups. Scene JSON and HTML instance a shared circular mesh at each bar position when supplied with a reinforcement catalog.
- The native model resolves bar offsets for supported groups with explicit spacing. The scene and HTML exports draw the supported straight groups.
- The native model and the scene adapter support hook-free single-bend reinforcement, including supported groups with explicit spacing.
- A common placement API covers supported reinforcement groups. The scene and HTML exports draw supported single-bend groups with an explicit count of two.
- Bar-count mode also reads the count stored directly in supported group definitions. The native model and scene adapter support hook-free U-shaped reinforcement and its confirmed groups.
- The native reinforcing bar geometry exposes the actual catalog diameter, centerline and group translations together.
- The native model, scene JSON and HTML resolve supported straight bar groups between a wall step and a split end face.
- The native model, scene JSON and HTML resolve supported circular bar groups between a curved wall fitting and a staggered splitter.
- The native model, scene JSON and HTML resolve supported straight groups between a staggered split and the end of a wall.
- The native model, scene JSON and HTML resolve supported split bars where a circular leg joins a straight leg ending at a wall face or sloped cut.
- The native model, scene JSON and HTML resolve supported long circular bars whose straight leg ends at a staggered lap or a sloped cut.
- The native model, scene JSON and HTML resolve the paired short straight axes ending at a sloped wall cut.
- The native model, scene JSON and HTML resolve supported U-shaped bar groups at split wall ends.
- The native model, scene JSON and HTML resolve supported radial stirrups with end hooks along a circular guide.

- The native API exposes saved numbering relationships with both transaction bounds and their unique active entries.
  A numbering reference can resolve its source row and GUID from table 1 or 131 using the saved identifier and marker.
- The native API exposes saved modification events with object, event and attribute references.
  Weld updates can resolve a table 20 time reference alongside their journal dependency.
- `Db2Document.ReadNumberingSeries()` reads known numbering series labels and raw fields from `.db2`.

- Native readers and JSON export for shape definitions and polygon geometry (`.xml`, `.tez`). Model parts expose the catalog shape GUID for supported items.
- Scene JSON and HTML can draw catalog items from a supplied shape catalog, including polygon faces with holes and open surfaces.
- Scene JSON and HTML extrude the confirmed parametric L135×85×10 angle with a rounded root and square toes.
- The native angle profile supplies the same root and toe arcs to the scene adapter and bolt passage solver.
- The model reads supported round type-38 operands. Scene JSON and HTML join a confirmed coaxial operand to its round host as one stepped solid.
- The model reads supported triangular type-39 bevel cutters. Scene JSON and HTML subtract their finite prisms.
- The model and scene reconstruct straight-edged form-2 `PL` plates when the stored contour origin confirms a signed depth-1 offset.
- The model and scene support the signed centered depth offset of solid form-50 `D` sections when confirmed by the stored part origin.
- Numeric form-82 slab contours tolerate additional normal-coordinate roundoff when the saved reference point confirms the positive face.
- The profile catalogue reads supported fixed outer contours with circular holes. Scene and HTML extrude these outlines for form-60 `P` members with a confirmed placement.
- Straight four-corner form-2 `PL` plates support plane code 1 and depth code 2 when both reference points confirm the placed face edge.
- Scene and HTML resolve depth-2 catalogue item placement when the saved origin agrees with the shape bounds and stored reference point.
- `HistoryDocument.ReadChanges()` and `tdbio history` read revisions and linked object actions from the main `history.db` file.
  Actions expose the stored GUIDs, numeric code and known kind (added, modified or removed).
- `Db1Document.ReadPoolSaveStamps()` and `tdbio text --pool-save-stamps` expose save dates and times from the model string pool.
- `DrawingDocument` reads the header and identifier list of a version 9.52 drawing file (`.dg`) and exposes the
  remaining content as raw bytes. `ReadSections()` walks the sections in file order and exposes their rows.
  `ReadTextSection()` joins drawing text chains, including embedded XML.
  `ReadViews()` and `ReadMarkTextLinks()` expose view numbers and stored links to these text chains.
  `ReadViewGeometry()` exposes the two stored view coordinate systems, their planar bounds and the scale value.
  It also exposes the view's optional model object GUID and stored position pairs.
  `PaperOrigin` and `ToPaperPoint()` expose the view's paper placement.
  `ReadViewShorteningIntervals()` exposes the stored X-axis cut bounds, and view geometry exposes the paper gap.
  `ReadViewPlacementLinks()` exposes the stored relative directions between views on the sheet.
  `TransformPlanePoint()` maps local XY points through a stored coordinate system.
  `ReadViewLabelLinks()` exposes the links from views to their label XML.
  `ReadModelObjectReferences()` reads stored links from drawing records to model objects.
  `ReadViewObjectLinks()` and `ReadViewObjectDetails()` expose the model object and assembly links in sections 43 and 44.
  `ReadObjectIndex()` reads the drawing's stored object IDs, types, view numbers and related object IDs.
  `ReadPluginReferences()` exposes the stored links to plug-in names.
  `ReadModelObjectAssociations()` and `ReadPluginObjectLinks()` expose direct drawing-to-model links and plug-in associations.
  `ReadDimensions()`, `ReadDimensionSets()` and `ReadDimensionModelObjectLinks()` expose drawing dimensions, sets and model links.
  `ReadDimensionObjectReferences()` exposes the dimension references from sections 29 and 30.
  `ReadDimensionSetObjectReferences()` reads the dimension set references from section 35.
  `ReadNextObjectId()` reads the stored drawing object counter.
  `ReadPlaneLabelReferences()` exposes stored plane label references and their coordinate pairs.
  Dimensions expose the set reference point and paper line offset, and compute a line point in view coordinates.
  `ReadSectionMarks()` reads straight section marks with their two stored points, text chain links and section view number.
  `ReadSectionViewLinks()` reads the stored links between section views and section marks from section 34.
  `ReadDetailMarks()` reads circular detail marks, their view links and label references.
  `ReadTextAnnotations()` and `ReadAnnotationPlaneLinks()` expose text annotations and their model plane links.
  `ReadType278Objects()` reads local coordinate systems. `ReadGeometryGroups()` and `ReadGeometryGroupLinks()`
  read the geometry group records and their associations with those objects.
  `ReadGeometryPointRecords()` reads XYZ points from the stored geometry records.
  `ReadGeometryChain()` follows an object's stored geometry links.
  `ReadGrids()` and `ReadGridLines()` expose drawing grids, their grid lines and model GUIDs.
  Grid lines also expose their stored color and line type codes.
- `ProfileCatalogDocument` reads version 10 `profdb.bin` name indexes, numeric properties and raw sections. The CLI reports catalog counts and exports the index and properties as native JSON. Scene and HTML export can use an explicitly supplied catalog to extrude supported I-sections or size proxy boxes. The native model exposes the center shift for supported I-section positioning.
- `Db1Document.ReadGridPlaneLabels()` reads the labels of model grid planes from table 139.
- `ModelPart.LocalFrame` pairs the part origin in table 10 with the stored directions in table 47. Native model JSON includes the resolved frame.
- `ModelPart.StoredGeometry` resolves part nodes in table 127 and their stored point lists in table 36. Native model JSON includes the resolved geometry records.
  Each point exposes its stored parameters and the corner radius for rounding and arc codes.
- `ModelPart.CenteredPlateGeometry` and native JSON expose both face contours of supported base plates in model coordinates, including depth-positioned plates, symmetric line chamfers and circular corner arcs.
- The native model reads supported parametric D and PD sections. Scene and HTML extrude centered circular profiles, including fixed circular hollow sections from a supplied catalog.
- The native model exposes supported polybeam paths with tangent rounds or three-point arcs.
  `ResolveRoundPolybeamGeometry()` returns the circular sweep and tangent legs for centered hollow round sections used by Scene JSON and HTML.
- The native model reads the height and radial placement of supported rectangular sections on horizontal arcs. Scene JSON and HTML sweep those sections and apply vertical end fittings at reference endpoints.
- The native model exposes both circular boundaries of a horizontal rectangular polybeam, including supported end fittings.
- Scene JSON and HTML subtract horizontal plate tools from supported straight and curved rectangular prisms, including partial cuts within the height. A supplied catalog can resolve numeric plate thicknesses for these tools.
- The native model reads positioned BL polygonal cutters. Scene JSON and HTML apply supported horizontal cutters to slabs and handle overlapping cuts at different heights.
- The native model resolves how supported straight-edged cutters intersect both face planes of a plate, including the offset across inclined cuts.
- The native model exposes outward boundary planes for supported convex contour tools, straight rectangular cuts and triangular bevels.
- Scene JSON and HTML apply convex vertical BL and PL through cuts to straight rectangular sections after end fittings and horizontal cuts.
- The native model and JSON expose the start and end dimensions of supported tapered rectangular PRMD cutting tools.
- The native PRMD geometry supplies outward boundary planes and can align its end contour to a nearby contact plane.
- The native model reads supported straight PL cutting tools. Scene JSON and HTML apply their finite rectangular cuts.
- The native model reads tapered PHI I-sections with equal flanges. Scene JSON and HTML extrude them using the thickness normal to the sloping flange.
- Scene JSON and HTML render supported independent PRMD pockets opening on one planar face of a straight rectangular part.
- Scene JSON and HTML apply supported numeric form 2 contour cutters with an unambiguous profile catalog.
- Scene and HTML extrude centered rectangular hollow profiles when the supplied catalog confirms their dimensions and corner radius.
- The native model reads straight L section dimensions and supported placement offsets. A matching fixed profile in the supplied catalog adds root and toe radii for scene and HTML export.
- Straight PL sections expose native dimensions and supported positioning. Scene and HTML export place the flat bar using its saved axes and end offsets.
- The native model reads supported UPE positioning. Scene and HTML export extrude parallel channels with radii from a matching profile in the supplied catalog.
- Straight parts with supported numeric rectangular profiles expose native dimensions and placement. Scene and HTML reconstruct them without a catalog.
- Scene and HTML reconstruct supported contour slabs with numeric thickness when the supplied model catalog has no profile with that name.
- The native model links solid geometry operands to their target parts. Scene, HTML and IFC omit the linked cutting tools as separate solids.
- The native API and JSON resolve fitting and plane-cut relationships, with the stored origin, plane directions and unit normal.
- Scene and HTML apply resolved end fittings to reconstructed straight sections, including skew ends and extensions.
- Scene and HTML apply plane cuts to reconstructed solids, closing each cut face around the section boundaries and holes.
- Scene and HTML apply supported straight-edged PL through cuts to centered plates, including internal openings, edge notches, cuts that split the plate and inclined cuts with matching boundary topology.
- Scene JSON and HTML use reconstructed meshes for centered plates with simple convex or concave contours and report the remaining proxy boxes.
- `Db1Document.ReadModelPlanes()` reads the stored names and second spans of model planes from
  table 138, including planes without grid labels.
- `Db1Document.ReadGridDefinitions()` reads rectangular grid definitions and expands their coordinate expressions.
- `Db1Document.ReadGridPlaneGeometry()` resolves the saved origin and direction vectors of model grid planes.
  `GridPlaneGeometry.IntersectView()` computes a clipped segment in a supplied drawing view frame.
  `GridPlaneGeometry.IntersectFiniteView()` additionally clips to the saved grid plane spans.
  `ReadMarkPositionLinks()` and `ReadMarkPositions()` expose mark position links and coordinate pairs.
  `ReadModelObjectLabelLinks()` exposes the stored model object GUIDs and links to drawing label text chains.
  `ReadNumericProperties()` and `ReadTextProperties()` decode the two named property sections.
  Their link readers expose the stored scopes, and `ReadViewPropertyPresets()` resolves the names assigned to views.
  `ReadSize()` reads the saved drawing width and height in millimetres and verifies the duplicate values.
  `tdbio info` reports the header entry count and the location and length of the content.
- `DrawingLayoutDocument` opens uncompressed drawing layouts (`.lay`) of versions 7.98 and 9.52.
  It reads layout sections, named sizes, table sets, table references and placement. `tdbio info` reports the layout header.
  Version 9.52 also exposes stored layout options and frame records.
- `DrawingSnapshotDocument` reads the size, title and first view ID of an uncompressed `.dg.dpm` drawing snapshot.
  The graphic data is available as raw bytes. `tdbio info` reports the snapshot header.
  `ReadLeadingViewHeaders()` reads view metadata through the first view with graphic objects.
  View headers expose their stored coordinate systems and read legacy paper origins at single precision.
  View headers also map view-relative graphic points to the sheet and to the model view plane.
  `ReadLeadingViewObjects()` reads graphic object boundaries and straight segments of the first populated view.
  `ReadGraphicViews()` also walks subsequent views, retaining repeated graphic records and reading straight
  contour segments. Both readers support layouts 0x71, 0x74, 0x76 and 0x78 and preserve counted hatch families.
  `DrawingSnapshotGraphicObject.Arcs` provides circular segments with their stored sagitta ratio and signed sweep.
  `Circles` and `Points` expose circles and standalone positions in view coordinates.
  `Texts` exposes text and font names with their stored positions, rotations and heights.
  `Symbols` and `Images` expose symbol and image references and their stored placement.
  `ContourGroups` exposes ordered contour segments and attached hatch line families.
  `Commands` preserves mixed graphic command order, byte ranges and references to the decoded entries.
  Run styles expose stored color and line type codes. Hatch headers expose both stored color codes.
  Hatch placement exposes the stored scale, origin and rotation, with projection for uniform scales.
  Native snapshot JSON is available through `ToJson()`, `WriteJson()` and `tdbio export sheet.dg.dpm`.

### Breaking

- `DbvDocument` no longer has the raw properties `B`, `C`, `L1`, `L2` and `T` of 0.1.0. Use `BaseOffset` for `B`,
  `CurrentOffset` for `T[1]`, `LastEventOffset` for `T[4]`, `ListHeader[3]` for `T[0]` (the reader rejects a file where
  they differ) and `C9Records.Count` for `T[5]`. `C`, `L1`, `L2`, `T[2]` and `T[3]` have no property; their bytes stay
  in `Payload`, at the offsets `docs/public-api.md` gives. The reader warns when `C` is not 5 or when `T[2]` or `T[3]`
  is not 0; it does not check `L1` and `L2`.

### Changed

- The IFC output of the object model is kept apart from the native engine in `src/TdbIO/Ifc`. With
  `BuildNativeCoreOnly=true` the engine is compiled without it, which CI does together with `TdbIO.Scene`; the package
  keeps the same public types.
- `dotnet pack` compares the public API of the library with the last published version.
- `tools/pack-release.ps1` checks that `TdbIO.Scene` depends on exactly the packed `TdbIO` version and on a released
  `IOScene`. `release.yml` publishes the packages to NuGet before it creates the GitHub release, and updates a release
  that an earlier run of the same tag left.
- `tdbio info` prints the values it could read when a text section is broken, and reports that error.
- `--encoding` is checked against the kind of the file before the file is opened. It applies to model databases and
  DBV@ files as well as templates and reports, and `tdbio export` takes it.
- The DSTV NC reader and the template lexer stream their lines and tokens instead of holding them as lists.
- The gzip reader takes the unpacked size in the trailer as the initial size of its buffer.
- Text rows with marker `0x0C` are rejected; only `0x04` was seen in text sections.

### Fixed

- IFC exports record the version of the TdbIO library in `IfcApplication.Version`.
- The text values of table rows are no longer required to be UTF-8. They are single-byte in the code page of the system
  that saved the model, so `ReadModel()` and `tdbio export` failed with `invalid UTF-8 string` on every model saved on a
  non-English system. Each value is now read as ASCII or UTF-8 when its bytes are, else in code page 1251 or 1252,
  chosen once for the whole file.
- `tdbio` no longer fails with an unhandled `ArgumentException` on a path of blanks, and `tdbio info` no longer fails as
  a whole when one text section of a model database is broken.
- A template reports the offset of an error as a character offset of its text, and tuple nesting is limited like block
  nesting.

- Part marks now apply the series start number in native JSON, scene and IFC. The stored position remains available, and native JSON includes the resolved fabrication position when available.

- The object model follows the numbering entry ID at offset 8 of table 105 to resolve part and assembly marks.

- Finite straight PL cuts can rebuild thin cut-wall caps and use the stored tool axis when the reference end is slightly displaced.
- Finite rectangular cuts can close when a thin facet collapses into paired edges during mesh welding.
- Scene JSON and HTML preserve horizontal contour cuts when rounding between nested layers shifts their shared edges.
- Centered plate contours preserve a shared tangent point where two adjacent circular rounds consume their connecting edge.
- Scene and IFC exports no longer use digits in a catalog shape GUID as proxy dimensions.

## [0.1.0] - 2026-11-14

First release of TdbIO.

### Added

- `TdbFile.DetectKind` and `TdbFile.Open` for paths and streams: the kind of a file is found from its content (reports by
  their `.xsr` name), and the file is read into a typed, read-only document.
- Gzip unpacking with checks of the header, the size and the CRC-32, capped by `TdbReadOptions.MaxUnpackedLength`
  (1 GiB by default).
- Model databases (`.db1`): header, id map, text sections and chains, save stamp dates (`TextChain.SavedAt`), and the
  table sections with a row view that stores no row objects (`Db1Document.ReadTables`).
- Model records files (`.db2`), DBV@ files, id range files (`.idrm`), `guid.mapper` and the header of `history.db`.
- DSTV NC files (`.nc1`): the `ST` header fields and the blocks, with `AK` and `BO` lines parsed.
- Templates (`.tpl`, `.rpt`) as a tree of blocks and properties, and reports (`.xsr`) as lines and pages, with encoding
  detection (ASCII, UTF-8, code pages 1251 and 1252) or a forced encoding.
- `InvalidDataException` with the offset of the problem in the message and in `Data["Offset"]`, and
  `TdbDocument.Warnings` for values that are kept although they differ from what is expected.
- The `tdbio` command line tool (package `TdbIO.Cli`) with the commands `info`, `tables` and `text`, text or JSON
  output, and exit codes 0, 1 and 2.
- Targets .NET 8 and .NET 10, with no package dependencies. The library never writes to the console.

### Not yet supported

- The content of table rows and `.db2` rows is given as raw bytes; it is not decoded into model objects.
- Drawing files are recognised but not read. Of `history.db` only the header is read.
- Gzip data with more than one member, with bytes after the compressed data or with header flags, and UTF-16 templates
  and reports, are rejected.
