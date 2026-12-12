using System.Globalization;
using System.Reflection;
using System.Text;
using TdbIO;
using TdbIO.Internal;

namespace TdbIO.Internal.Export;

/// <summary>
/// Exports <see cref="TeklaModel"/> to Industry Foundation Classes (IFC2x3 / IFC4)
/// in ISO 10303-21 STEP physical file format.
/// </summary>
/// <remarks>
/// Target-format output, not native decoding: this folder is excluded from the native engine build
/// (<c>BuildNativeCoreOnly</c>), which the scene adapter is compiled against.
/// </remarks>
internal static class IfcExporter
{
    private const string DegreeInRadians = "0.017453292519943278";

    private static readonly string ApplicationVersion = typeof(IfcExporter).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "unknown";

    /// <summary>Writes a <see cref="TeklaModel"/> to an IFC file at the specified path.</summary>
    public static void WriteFile(TeklaModel model, string path, TeklaIfcExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(path);

        using var fs = File.Create(path);
        using var writer = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 65536);
        Write(model, writer, options, Path.GetFileName(path));
    }

    /// <summary>Writes a <see cref="TeklaModel"/> to a <see cref="Stream"/>.</summary>
    public static void Write(TeklaModel model, Stream stream, TeklaIfcExportOptions? options = null, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(stream);

        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 65536, leaveOpen: true);
        Write(model, writer, options, fileName);
    }

    /// <summary>Converts a <see cref="TeklaModel"/> to an IFC STEP string.</summary>
    public static string ToString(TeklaModel model, TeklaIfcExportOptions? options = null)
    {
        using var sw = new StringWriter(CultureInfo.InvariantCulture);
        Write(model, sw, options, "model.ifc");
        return sw.ToString();
    }

    /// <summary>Writes a <see cref="TeklaModel"/> to a <see cref="TextWriter"/>.</summary>
    public static void Write(
        TeklaModel model,
        TextWriter writer,
        TeklaIfcExportOptions? options = null,
        string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(writer);

        model.ValidateFiniteNumbers();

        options ??= new TeklaIfcExportOptions();
        fileName ??= "model.ifc";

        bool isIfc4 = string.Equals(options.SchemaVersion, "IFC4", StringComparison.OrdinalIgnoreCase);
        string schemaName = isIfc4 ? "IFC4" : "IFC2X3";
        string viewDef = isIfc4 ? "ViewDefinition [DesignTransferView_1.0]" : "ViewDefinition [CoordinationView_V2.0]";

        var w = new StepWriter();

        // 1. Project infrastructure & Owner History
        int personId = w.Add("IFCPERSON", $"$,{StepWriter.Str(options.Author)},$,$,$,$,$,$");
        int orgId = w.Add("IFCORGANIZATION", $"$,{StepWriter.Str(options.Organization)},$,$,$");
        int personOrgId = w.Add("IFCPERSONANDORGANIZATION", $"{StepWriter.Ref(personId)},{StepWriter.Ref(orgId)},$");
        int appId = w.Add("IFCAPPLICATION", $"{StepWriter.Ref(orgId)},{StepWriter.Str(ApplicationVersion)},{StepWriter.Str(options.Application)},'TdbIO'");

        int epochSeconds = (int)(DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds;
        int ownerHistoryId = w.Add("IFCOWNERHISTORY",
            $"{StepWriter.Ref(personOrgId)},{StepWriter.Ref(appId)},.READWRITE.,.NOCHANGE.,$,$,$,{epochSeconds}");

        // 2. Units & Geometric Context
        int lengthUnitId = w.Add("IFCSIUNIT", options.ConvertMmToMetres ? "*,.LENGTHUNIT.,$,.METRE." : "*,.LENGTHUNIT.,.MILLI.,.METRE.");
        int radianId = w.Add("IFCSIUNIT", "*,.PLANEANGLEUNIT.,$,.RADIAN.");
        int dimExpId = w.Add("IFCDIMENSIONALEXPONENTS", "0,0,0,0,0,0,0");
        int angleMeasureId = w.Add("IFCMEASUREWITHUNIT", $"IFCPLANEANGLEMEASURE({DegreeInRadians}),{StepWriter.Ref(radianId)}");
        int degreeUnitId = w.Add("IFCCONVERSIONBASEDUNIT", $"{StepWriter.Ref(dimExpId)},.PLANEANGLEUNIT.,'DEGREE',{StepWriter.Ref(angleMeasureId)}");
        int areaUnitId = w.Add("IFCSIUNIT", "*,.AREAUNIT.,$,.SQUARE_METRE.");
        int volumeUnitId = w.Add("IFCSIUNIT", "*,.VOLUMEUNIT.,$,.CUBIC_METRE.");

        int unitAssignmentId = w.Add("IFCUNITASSIGNMENT",
            StepWriter.List(StepWriter.Ref(lengthUnitId), StepWriter.Ref(degreeUnitId), StepWriter.Ref(areaUnitId), StepWriter.Ref(volumeUnitId)));

        int originPointId = w.Add("IFCCARTESIANPOINT", StepWriter.List(StepWriter.Real(0), StepWriter.Real(0), StepWriter.Real(0)));
        int axisZId = w.Add("IFCDIRECTION", StepWriter.List(StepWriter.Real(0), StepWriter.Real(0), StepWriter.Real(1)));
        int axisXId = w.Add("IFCDIRECTION", StepWriter.List(StepWriter.Real(1), StepWriter.Real(0), StepWriter.Real(0)));
        int worldPlacement3dId = w.Add("IFCAXIS2PLACEMENT3D",
            $"{StepWriter.Ref(originPointId)},{StepWriter.Ref(axisZId)},{StepWriter.Ref(axisXId)}");

        int mainContextId = w.Add("IFCGEOMETRICREPRESENTATIONCONTEXT",
            $"$,'Model',3,1.E-05,{StepWriter.Ref(worldPlacement3dId)},$");
        int bodySubContextId = w.Add("IFCGEOMETRICREPRESENTATIONSUBCONTEXT",
            $"'Body','Model',*,*,*,*,{StepWriter.Ref(mainContextId)},$,.MODEL_VIEW.,$");

        // 3. Spatial Hierarchy: Project -> Site -> Building -> Storey
        string projectName = options.ProjectName
            ?? (model.ModelGuid != Guid.Empty ? $"Tekla Model {model.ModelGuid:D}" : "Tekla Model");
        string buildingName = options.BuildingName;
        string storeyName = options.StoreyName;

        string projectGuid = model.ModelGuid != Guid.Empty
            ? IfcGuid.ToIfcGuid(model.ModelGuid)
            : IfcGuid.NewGuid();

        int projectId = w.Add("IFCPROJECT",
            $"{StepWriter.Str(projectGuid)},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(projectName)},$,$,$,$,({StepWriter.Ref(mainContextId)}),{StepWriter.Ref(unitAssignmentId)}");

        int sitePlacementId = w.Add("IFCLOCALPLACEMENT", $"$,{StepWriter.Ref(worldPlacement3dId)}");
        int siteId = w.Add("IFCSITE",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},'Default Site',$,$,{StepWriter.Ref(sitePlacementId)},$,$,.ELEMENT.,$,$,$,$,$");

        int buildingPlacementId = w.Add("IFCLOCALPLACEMENT", $"{StepWriter.Ref(sitePlacementId)},{StepWriter.Ref(worldPlacement3dId)}");
        int buildingId = w.Add("IFCBUILDING",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(buildingName)},$,$,{StepWriter.Ref(buildingPlacementId)},$,$,.ELEMENT.,$,$,$");

        int storeyPlacementId = w.Add("IFCLOCALPLACEMENT", $"{StepWriter.Ref(buildingPlacementId)},{StepWriter.Ref(worldPlacement3dId)}");
        int storeyId = w.Add("IFCBUILDINGSTOREY",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(storeyName)},$,$,{StepWriter.Ref(storeyPlacementId)},$,$,.ELEMENT.,{StepWriter.Real(0)}");

        w.Add("IFCRELAGGREGATES",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,{StepWriter.Ref(projectId)},({StepWriter.Ref(siteId)})");
        w.Add("IFCRELAGGREGATES",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,{StepWriter.Ref(siteId)},({StepWriter.Ref(buildingId)})");
        w.Add("IFCRELAGGREGATES",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,{StepWriter.Ref(buildingId)},({StepWriter.Ref(storeyId)})");

        // 4. Material Cache
        var materialCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // 5. Parts Mapping
        double scale = options.ConvertMmToMetres ? 0.001 : 1.0;
        var partStepIds = new Dictionary<int, int>();
        var standalonePartIds = new List<int>();

        foreach (var part in model.Parts)
        {
            if (part.IsCuttingOperand)
                continue;

            int? shapeRepId = null;
            if (options.ExportGeometry && part.StartPoint.HasValue && part.EndPoint.HasValue)
            {
                var p0 = part.StartPoint.Value;
                var p1 = part.EndPoint.Value;
                int? brepId = part.ResolveParametricProfileMemberGeometry() is { } parametric
                    ? WriteOutlineFacetedBrep(w, parametric, scale)
                    : null;
                if ((brepId ?? WritePartFacetedBrep(w, p0, p1, part.Profile, scale)) is int geomId)
                {
                    shapeRepId = w.Add("IFCSHAPEREPRESENTATION",
                        $"{StepWriter.Ref(bodySubContextId)},'Body','Brep',({StepWriter.Ref(geomId)})");
                }
            }

            int? prodShapeId = shapeRepId.HasValue
                ? w.Add("IFCPRODUCTDEFINITIONSHAPE", $"$,$,({StepWriter.Ref(shapeRepId.Value)})")
                : null;

            int elemPlacementId = w.Add("IFCLOCALPLACEMENT",
                $"{StepWriter.Ref(storeyPlacementId)},{StepWriter.Ref(worldPlacement3dId)}");

            string ifcType = ClassifyPart(part);
            string elemGuid = part.IfcGuid;
            string elemName = string.IsNullOrEmpty(part.Name) ? $"Part_{part.Id}" : part.Name;
            string elemTag = part.Id.ToString(CultureInfo.InvariantCulture);

            int partStepId = AddIfcProduct(w, ifcType, elemGuid, ownerHistoryId, elemName, elemPlacementId, prodShapeId, elemTag, isIfc4);
            partStepIds[part.Id] = partStepId;

            // Material
            if (!string.IsNullOrEmpty(part.Material))
            {
                if (!materialCache.TryGetValue(part.Material, out int matId))
                {
                    matId = w.Add("IFCMATERIAL", isIfc4 ? $"{StepWriter.Str(part.Material)},$,$" : StepWriter.Str(part.Material));
                    materialCache[part.Material] = matId;
                }
                w.Add("IFCRELASSOCIATESMATERIAL",
                    $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,({StepWriter.Ref(partStepId)}),{StepWriter.Ref(matId)}");
            }

            // Properties
            if (options.ExportProperties)
            {
                WritePartProperties(w, partStepId, part, ownerHistoryId, scale);
            }

            if (!options.ExportAssemblies || part.Assembly == null)
            {
                standalonePartIds.Add(partStepId);
            }
        }

        // 6. Assemblies Mapping
        var assemblyStepIds = new List<int>();
        if (options.ExportAssemblies)
        {
            foreach (var asm in model.Assemblies)
            {
                int asmPlacementId = w.Add("IFCLOCALPLACEMENT",
                    $"{StepWriter.Ref(storeyPlacementId)},{StepWriter.Ref(worldPlacement3dId)}");

                string asmGuid = asm.IfcGuid;
                string asmName = string.IsNullOrEmpty(asm.Name) ? $"Assembly_{asm.Id}" : asm.Name;
                string asmTag = asm.Id.ToString(CultureInfo.InvariantCulture);

                int asmStepId = w.Add("IFCELEMENTASSEMBLY",
                    $"{StepWriter.Str(asmGuid)},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(asmName)},$,$,{StepWriter.Ref(asmPlacementId)},$,{StepWriter.Str(asmTag)},.NOTDEFINED.,.NOTDEFINED.");
                assemblyStepIds.Add(asmStepId);

                // Relate parts to this assembly
                var childPartStepIds = new List<int>();
                foreach (var childPart in asm.Parts)
                {
                    if (partStepIds.TryGetValue(childPart.Id, out int childStepId))
                    {
                        childPartStepIds.Add(childStepId);
                    }
                }

                if (childPartStepIds.Count > 0)
                {
                    w.Add("IFCRELAGGREGATES",
                        $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,{StepWriter.Ref(asmStepId)},{StepWriter.List(childPartStepIds.Select(StepWriter.Ref))}");
                }

                if (options.ExportProperties)
                {
                    WriteAssemblyProperties(w, asmStepId, asm, ownerHistoryId);
                }
            }
        }

        // 7. Bolts Mapping
        var boltStepIds = new List<int>();
        if (options.ExportBolts)
        {
            foreach (var bolt in model.Bolts)
            {
                int boltPlacementId = w.Add("IFCLOCALPLACEMENT",
                    $"{StepWriter.Ref(storeyPlacementId)},{StepWriter.Ref(worldPlacement3dId)}");

                string boltGuid = bolt.IfcGuid;
                string boltTag = bolt.Id.ToString(CultureInfo.InvariantCulture);

                int boltStepId = w.Add("IFCMECHANICALFASTENER",
                    isIfc4
                        ? $"{StepWriter.Str(boltGuid)},{StepWriter.Ref(ownerHistoryId)},'Bolt Group',$,$,{StepWriter.Ref(boltPlacementId)},$,{StepWriter.Str(boltTag)},$,$,.BOLT."
                        : $"{StepWriter.Str(boltGuid)},{StepWriter.Ref(ownerHistoryId)},'Bolt Group',$,$,{StepWriter.Ref(boltPlacementId)},$,{StepWriter.Str(boltTag)},$,$");
                boltStepIds.Add(boltStepId);

                if (options.ExportProperties)
                {
                    WriteBoltProperties(w, boltStepId, bolt, ownerHistoryId);
                }
            }
        }

        // 8. Welds Mapping
        var weldStepIds = new List<int>();
        if (options.ExportWelds)
        {
            foreach (var weld in model.Welds)
            {
                int weldPlacementId = w.Add("IFCLOCALPLACEMENT",
                    $"{StepWriter.Ref(storeyPlacementId)},{StepWriter.Ref(worldPlacement3dId)}");

                string weldGuid = weld.IfcGuid;
                string weldTag = weld.Id.ToString(CultureInfo.InvariantCulture);

                int weldStepId = w.Add("IFCFASTENER",
                    isIfc4
                        ? $"{StepWriter.Str(weldGuid)},{StepWriter.Ref(ownerHistoryId)},'Weld',$,$,{StepWriter.Ref(weldPlacementId)},$,{StepWriter.Str(weldTag)},.WELD."
                        : $"{StepWriter.Str(weldGuid)},{StepWriter.Ref(ownerHistoryId)},'Weld',$,$,{StepWriter.Ref(weldPlacementId)},$,{StepWriter.Str(weldTag)}");
                weldStepIds.Add(weldStepId);

                if (options.ExportProperties)
                {
                    WriteWeldProperties(w, weldStepId, weld, ownerHistoryId);
                }
            }
        }

        // 9. Spatial Containment in Storey
        var containedIds = new List<int>();
        containedIds.AddRange(assemblyStepIds);
        containedIds.AddRange(standalonePartIds);
        containedIds.AddRange(boltStepIds);
        containedIds.AddRange(weldStepIds);

        if (containedIds.Count > 0)
        {
            w.Add("IFCRELCONTAINEDINSPATIALSTRUCTURE",
                $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,{StepWriter.List(containedIds.Select(StepWriter.Ref))},{StepWriter.Ref(storeyId)}");
        }

        // 10. Write complete STEP file
        w.WriteTo(writer, fileName, schemaName, viewDef, options.Application, options.Organization, options.Author);
    }

    private static string ClassifyPart(ModelPart part)
    {
        string name = part.Name.ToUpperInvariant();
        string profile = part.Profile.ToUpperInvariant();

        if (name.Contains("BEAM") || name.Contains("BALKA") || name.Contains("GIRDER") ||
            name.Contains("JOIST") || name.Contains("PURLIN") || name.Contains("RAFTER") || name.Contains("RIGEL"))
        {
            return "IFCBEAM";
        }

        if (name.Contains("COLUMN") || name.Contains("KOLONNA") || name.Contains("PILLAR") ||
            name.Contains("POST") || name.Contains("STANCHION") || name.Contains("STOIKA"))
        {
            return "IFCCOLUMN";
        }

        if (name.Contains("PLATE") || name.Contains("PLASTINA") || name.Contains("LIST") ||
            name.Contains("SLAB") || name.Contains("FLANGE") || name.Contains("WEB") ||
            name.Contains("STIFFENER") || profile.StartsWith("PL", StringComparison.OrdinalIgnoreCase))
        {
            return "IFCPLATE";
        }

        return "IFCMEMBER";
    }

    private static int AddIfcProduct(
        StepWriter w,
        string ifcType,
        string guid,
        int ownerHistoryId,
        string name,
        int placementId,
        int? shapeId,
        string tag,
        bool isIfc4)
    {
        string shapeArg = shapeId.HasValue ? StepWriter.Ref(shapeId.Value) : "$";
        return ifcType switch
        {
            "IFCBEAM" => w.Add("IFCBEAM",
                $"{StepWriter.Str(guid)},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(name)},$,$,{StepWriter.Ref(placementId)},{shapeArg},{StepWriter.Str(tag)}" + (isIfc4 ? ",.BEAM." : "")),
            "IFCCOLUMN" => w.Add("IFCCOLUMN",
                $"{StepWriter.Str(guid)},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(name)},$,$,{StepWriter.Ref(placementId)},{shapeArg},{StepWriter.Str(tag)}" + (isIfc4 ? ",.COLUMN." : "")),
            "IFCPLATE" => w.Add("IFCPLATE",
                $"{StepWriter.Str(guid)},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(name)},$,$,{StepWriter.Ref(placementId)},{shapeArg},{StepWriter.Str(tag)}" + (isIfc4 ? ",.NOTDEFINED." : "")),
            _ => w.Add("IFCMEMBER",
                $"{StepWriter.Str(guid)},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(name)},$,$,{StepWriter.Ref(placementId)},{shapeArg},{StepWriter.Str(tag)}" + (isIfc4 ? ",.MEMBER." : "")),
        };
    }

    // Null, with nothing written, when the axis is too short to give the box a direction.
    private static int? WritePartFacetedBrep(StepWriter w, ModelPoint p0, ModelPoint p1, string profile, double scale)
    {
        // Vector along the beam axis
        double dx = (p1.X - p0.X) * scale;
        double dy = (p1.Y - p0.Y) * scale;
        double dz = (p1.Z - p0.Z) * scale;
        double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);

        // 0.001 mm in the units of the output: the same limit as in the scene export.
        if (len < 0.001 * scale)
        {
            return null;
        }

        // Normalize direction
        double dirX = dx / len;
        double dirY = dy / len;
        double dirZ = dz / len;

        // Find perpendicular vectors (u and v)
        double perpX, perpY, perpZ;
        if (Math.Abs(dirZ) < 0.9)
        {
            // Cross product with Z (0, 0, 1)
            perpX = dirY;
            perpY = -dirX;
            perpZ = 0.0;
        }
        else
        {
            // Cross product with Y (0, 1, 0)
            perpX = -dirZ;
            perpY = 0.0;
            perpZ = dirX;
        }
        double perpLen = Math.Sqrt(perpX * perpX + perpY * perpY + perpZ * perpZ);
        if (perpLen > 1e-6)
        {
            perpX /= perpLen;
            perpY /= perpLen;
            perpZ /= perpLen;
        }

        // Second perpendicular vector: cross(dir, perp)
        double vX = dirY * perpZ - dirZ * perpY;
        double vY = dirZ * perpX - dirX * perpZ;
        double vZ = dirX * perpY - dirY * perpX;

        // Default half-width and half-height (approximate from profile if possible)
        var (halfWidthMm, halfHeightMm, _) = ProxyProfileDimensions.Estimate(profile);
        double hw = halfWidthMm * scale;
        double hh = halfHeightMm * scale;

        // 8 box vertices: 4 at p0, 4 at p1
        double x0 = p0.X * scale;
        double y0 = p0.Y * scale;
        double z0 = p0.Z * scale;
        double x1 = p1.X * scale;
        double y1 = p1.Y * scale;
        double z1 = p1.Z * scale;

        int[] pts = new int[8];
        // At start p0
        pts[0] = AddPoint(w, x0 - perpX * hw - vX * hh, y0 - perpY * hw - vY * hh, z0 - perpZ * hw - vZ * hh);
        pts[1] = AddPoint(w, x0 + perpX * hw - vX * hh, y0 + perpY * hw - vY * hh, z0 + perpZ * hw - vZ * hh);
        pts[2] = AddPoint(w, x0 + perpX * hw + vX * hh, y0 + perpY * hw + vY * hh, z0 + perpZ * hw + vZ * hh);
        pts[3] = AddPoint(w, x0 - perpX * hw + vX * hh, y0 - perpY * hw + vY * hh, z0 - perpZ * hw + vZ * hh);
        // At end p1
        pts[4] = AddPoint(w, x1 - perpX * hw - vX * hh, y1 - perpY * hw - vY * hh, z1 - perpZ * hw - vZ * hh);
        pts[5] = AddPoint(w, x1 + perpX * hw - vX * hh, y1 + perpY * hw - vY * hh, z1 + perpZ * hw - vZ * hh);
        pts[6] = AddPoint(w, x1 + perpX * hw + vX * hh, y1 + perpY * hw + vY * hh, z1 + perpZ * hw + vZ * hh);
        pts[7] = AddPoint(w, x1 - perpX * hw + vX * hh, y1 - perpY * hw + vY * hh, z1 - perpZ * hw + vZ * hh);

        // 6 faces (each as outer polyloop)
        var faces = new List<int>(6);
        faces.Add(CreateFace(w, pts[3], pts[2], pts[1], pts[0])); // start cap
        faces.Add(CreateFace(w, pts[4], pts[5], pts[6], pts[7])); // end cap
        faces.Add(CreateFace(w, pts[0], pts[1], pts[5], pts[4])); // bottom
        faces.Add(CreateFace(w, pts[1], pts[2], pts[6], pts[5])); // right
        faces.Add(CreateFace(w, pts[2], pts[3], pts[7], pts[6])); // top
        faces.Add(CreateFace(w, pts[3], pts[0], pts[4], pts[7])); // left

        int shellId = w.Add("IFCCLOSEDSHELL", StepWriter.List(faces.Select(StepWriter.Ref)));
        return w.Add("IFCFACETEDBREP", StepWriter.Ref(shellId));
    }

    // A straight extrusion of a polygonal outline. Null, with nothing written, for an outline with holes or arcs.
    private static int? WriteOutlineFacetedBrep(StepWriter w, ModelCatalogOutlineMemberGeometry member, double scale)
    {
        var outline = member.Outline;
        int count = outline.Boundary.Count;
        if (outline.OuterCircle is not null || outline.Holes.Count != 0 || count < 3)
            return null;

        double area = 0;
        for (int i = 0; i < count; i++)
        {
            var (a, b) = (outline.Boundary[i], outline.Boundary[(i + 1) % count]);
            area += a.X * b.Y - b.X * a.Y;
        }
        ModelVector3D x = member.SectionXAxis, y = member.SectionYAxis, axis = member.Axis;
        double handedness = x.Cross(y).Dot(axis);
        if (!(Math.Abs(area) > 0) || !(Math.Abs(handedness) > 0.5))
            return null;

        // Order the ring counterclockwise about the extrusion axis so that every face loop points outward.
        bool forward = area * handedness > 0;
        var start = new int[count];
        var end = new int[count];
        for (int i = 0; i < count; i++)
        {
            var point = outline.Boundary[forward ? i : count - 1 - i];
            start[i] = AddOutlinePoint(member.StartOrigin, point);
            end[i] = AddOutlinePoint(member.EndOrigin, point);
        }

        var faces = new List<int>(count + 2)
        {
            CreateFace(w, Enumerable.Reverse(start).ToArray()),
            CreateFace(w, end),
        };
        for (int i = 0; i < count; i++)
        {
            int next = (i + 1) % count;
            faces.Add(CreateFace(w, start[i], start[next], end[next], end[i]));
        }

        int shellId = w.Add("IFCCLOSEDSHELL", StepWriter.List(faces.Select(StepWriter.Ref)));
        return w.Add("IFCFACETEDBREP", StepWriter.Ref(shellId));

        int AddOutlinePoint(ModelVector3D origin, ProfileCatalogPoint point) => AddPoint(w,
            (origin.X + x.X * point.X + y.X * point.Y) * scale,
            (origin.Y + x.Y * point.X + y.Y * point.Y) * scale,
            (origin.Z + x.Z * point.X + y.Z * point.Y) * scale);
    }

    private static int AddPoint(StepWriter w, double x, double y, double z) =>
        w.Add("IFCCARTESIANPOINT", StepWriter.List(StepWriter.Real(x), StepWriter.Real(y), StepWriter.Real(z)));

    private static int CreateFace(StepWriter w, params int[] points)
    {
        int loopId = w.Add("IFCPOLYLOOP", StepWriter.List(points.Select(StepWriter.Ref)));
        int boundId = w.Add("IFCFACEOUTERBOUND", $"{StepWriter.Ref(loopId)},.T.");
        return w.Add("IFCFACE", StepWriter.List(StepWriter.Ref(boundId)));
    }

    private static void WritePartProperties(StepWriter w, int partStepId, ModelPart part, int ownerHistoryId, double scale)
    {
        var props = new List<int>();

        void AddLabel(string name, string? val)
        {
            if (!string.IsNullOrEmpty(val))
            {
                props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str(name)},$,IFCLABEL({StepWriter.Str(val)}),$"));
            }
        }

        void AddInteger(string name, int val)
        {
            props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str(name)},$,IFCINTEGER({val}),$"));
        }

        void AddReal(string name, double val)
        {
            props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str(name)},$,IFCREAL({StepWriter.RealExact(val)}),$"));
        }

        AddLabel("Tekla_PartMark", part.Mark);
        AddLabel("Tekla_Profile", part.Profile);
        AddLabel("Tekla_Material", part.Material);
        AddLabel("Tekla_Finish", part.Finish);
        AddInteger("Tekla_Class", part.Class);
        AddInteger("Tekla_Phase", part.Phase);
        if (part.Length > 0)
        {
            props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str("Tekla_Length")},$,IFCLENGTHMEASURE({StepWriter.RealExact(part.Length * scale)}),$"));
        }

        foreach (var (k, v) in part.StringAttributes)
        {
            AddLabel($"Tekla_{k}", v);
        }

        foreach (var (k, v) in part.NumericAttributes)
        {
            AddReal($"Tekla_{k}", v);
        }

        if (props.Count > 0)
        {
            int psetId = w.Add("IFCPROPERTYSET",
                $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},'Tekla_PartAttributes',$,{StepWriter.List(props.Select(StepWriter.Ref))}");
            w.Add("IFCRELDEFINESBYPROPERTIES",
                $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,({StepWriter.Ref(partStepId)}),{StepWriter.Ref(psetId)}");
        }
    }

    private static void WriteAssemblyProperties(StepWriter w, int asmStepId, ModelAssembly asm, int ownerHistoryId)
    {
        var props = new List<int>();

        void AddLabel(string name, string? val)
        {
            if (!string.IsNullOrEmpty(val))
            {
                props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str(name)},$,IFCLABEL({StepWriter.Str(val)}),$"));
            }
        }

        void AddInteger(string name, int val)
        {
            props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str(name)},$,IFCINTEGER({val}),$"));
        }

        AddLabel("Tekla_AssemblyMark", $"{asm.Prefix}{asm.PositionNumber}");
        AddLabel("Tekla_Prefix", asm.Prefix);
        AddInteger("Tekla_StartNumber", asm.StartNumber);
        AddInteger("Tekla_PositionNumber", asm.PositionNumber);
        AddInteger("Tekla_Class", asm.Class);
        AddInteger("Tekla_Phase", asm.Phase);
        AddInteger("Tekla_AssemblyType", asm.AssemblyType);

        foreach (var (k, v) in asm.StringAttributes)
        {
            AddLabel($"Tekla_{k}", v);
        }

        foreach (var (k, v) in asm.NumericAttributes)
        {
            props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str($"Tekla_{k}")},$,IFCREAL({StepWriter.RealExact(v)}),$"));
        }

        if (props.Count > 0)
        {
            int psetId = w.Add("IFCPROPERTYSET",
                $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},'Tekla_AssemblyAttributes',$,{StepWriter.List(props.Select(StepWriter.Ref))}");
            w.Add("IFCRELDEFINESBYPROPERTIES",
                $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,({StepWriter.Ref(asmStepId)}),{StepWriter.Ref(psetId)}");
        }
    }

    private static void WriteBoltProperties(StepWriter w, int boltStepId, ModelBolt bolt, int ownerHistoryId)
    {
        var props = new List<int>
        {
            w.Add("IFCPROPERTYSINGLEVALUE", $"'Tekla_HoleCount',$,IFCINTEGER({bolt.Holes.Count}),$"),
            w.Add("IFCPROPERTYSINGLEVALUE", $"'Tekla_PositionCount',$,IFCINTEGER({bolt.Positions.Count}),$"),
            w.Add("IFCPROPERTYSINGLEVALUE", $"'Tekla_Phase',$,IFCINTEGER({bolt.Phase}),$")
        };

        foreach (var (k, v) in bolt.StringAttributes)
        {
            props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str($"Tekla_{k}")},$,IFCLABEL({StepWriter.Str(v)}),$"));
        }

        int psetId = w.Add("IFCPROPERTYSET",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},'Tekla_BoltAttributes',$,{StepWriter.List(props.Select(StepWriter.Ref))}");
        w.Add("IFCRELDEFINESBYPROPERTIES",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,({StepWriter.Ref(boltStepId)}),{StepWriter.Ref(psetId)}");
    }

    private static void WriteWeldProperties(StepWriter w, int weldStepId, ModelWeld weld, int ownerHistoryId)
    {
        var props = new List<int>
        {
            w.Add("IFCPROPERTYSINGLEVALUE", $"'Tekla_CommonAttrId',$,IFCINTEGER({weld.CommonAttrId}),$"),
            w.Add("IFCPROPERTYSINGLEVALUE", $"'Tekla_Phase',$,IFCINTEGER({weld.Phase}),$")
        };

        foreach (var (k, v) in weld.StringAttributes)
        {
            props.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str($"Tekla_{k}")},$,IFCLABEL({StepWriter.Str(v)}),$"));
        }

        int psetId = w.Add("IFCPROPERTYSET",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},'Tekla_WeldAttributes',$,{StepWriter.List(props.Select(StepWriter.Ref))}");
        w.Add("IFCRELDEFINESBYPROPERTIES",
            $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,({StepWriter.Ref(weldStepId)}),{StepWriter.Ref(psetId)}");
    }
}
