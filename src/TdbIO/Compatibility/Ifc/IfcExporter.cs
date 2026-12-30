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
    // The precision of IFCGEOMETRICREPRESENTATIONCONTEXT, in output length units.
    private const string RepresentationPrecisionText = "1.E-05";
    private const double RepresentationPrecision = 1e-5;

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
            $"$,'Model',3,{RepresentationPrecisionText},{StepWriter.Ref(worldPlacement3dId)},$");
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

        // The native model retains duplicate rows, and its ID lookups select the last row.
        // Export those same occurrences only, so resolved links refer to unique IFC products.
        ModelAssembly[] assemblies = options.ExportAssemblies
            ? model.Assemblies.Where(asm => ReferenceEquals(model.FindAssembly(asm.Id), asm)).DistinctBy(asm => asm.Id).ToArray()
            : [];
        var exportedAssemblies = assemblies.ToHashSet();

        // 5. Parts Mapping
        double scale = options.ConvertMmToMetres ? 0.001 : 1.0;
        var partStepIds = new Dictionary<int, (int Product, int PlacementIndex, int RelativePlacement)>();
        var standalonePartIds = new List<int>();
        int partCount = 0, proxyBoxCount = 0, missingBodyCount = 0;

        foreach (var part in model.Parts)
        {
            if (!ReferenceEquals(model.FindPart(part.Id), part) || part.IsCuttingOperand || partStepIds.ContainsKey(part.Id))
                continue;
            partCount++;

            int? shapeRepId = null;
            ModelVector3D? proxyOrigin = null;
            if (options.ExportGeometry && part.StartPoint.HasValue && part.EndPoint.HasValue)
            {
                var p0 = part.StartPoint.Value;
                var p1 = part.EndPoint.Value;
                if (IfcRoundStock.Resolve(part, options.ConvertMmToMetres, out bool stationMismatch) is { } round)
                {
                    int solidId = WriteRoundStock(w, round, axisZId);
                    shapeRepId = w.Add("IFCSHAPEREPRESENTATION",
                        $"{StepWriter.Ref(bodySubContextId)},'Body','SweptSolid',({StepWriter.Ref(solidId)})");
                }
                else
                {
                    int? brepId = part.ResolveParametricProfileMemberGeometry() is { } parametric
                        ? WriteOutlineFacetedBrep(w, parametric, scale)
                        : part.ResolveRectangularMemberGeometry() is { } rectangular
                            ? WriteRectangularFacetedBrep(w, rectangular, scale)
                            : null;
                    if (brepId is null)
                    {
                        brepId = WritePartFacetedBrep(w, p0, p1, part.Profile, scale, stationMismatch, out proxyOrigin);
                        if (brepId.HasValue) proxyBoxCount++;
                    }
                    if (brepId is int geomId)
                    {
                        shapeRepId = w.Add("IFCSHAPEREPRESENTATION",
                            $"{StepWriter.Ref(bodySubContextId)},'Body','Brep',({StepWriter.Ref(geomId)})");
                    }
                }
            }

            if (shapeRepId is null) missingBodyCount++;
            int? prodShapeId = shapeRepId.HasValue
                ? w.Add("IFCPRODUCTDEFINITIONSHAPE", $"$,$,({StepWriter.Ref(shapeRepId.Value)})")
                : null;

            int partPlacementId = worldPlacement3dId;
            if (proxyOrigin is { } origin)
            {
                int anchor = AddExactPoint(w, origin);
                partPlacementId = w.Add("IFCAXIS2PLACEMENT3D",
                    $"{StepWriter.Ref(anchor)},{StepWriter.Ref(axisZId)},{StepWriter.Ref(axisXId)}");
            }
            int elemPlacementIndex = w.EntityCount;
            int elemPlacementId = w.Add("IFCLOCALPLACEMENT",
                $"{StepWriter.Ref(storeyPlacementId)},{StepWriter.Ref(partPlacementId)}");

            string ifcType = ClassifyPart(part);
            string elemGuid = part.IfcGuid;
            string elemName = string.IsNullOrEmpty(part.Name) ? $"Part_{part.Id}" : part.Name;
            string elemTag = part.Id.ToString(CultureInfo.InvariantCulture);

            int partStepId = AddIfcProduct(w, ifcType, elemGuid, ownerHistoryId, elemName, elemPlacementId, prodShapeId, elemTag, isIfc4);
            partStepIds.Add(part.Id, (partStepId, elemPlacementIndex, partPlacementId));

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

            if (part.Assembly is null || !exportedAssemblies.Contains(part.Assembly))
            {
                standalonePartIds.Add(partStepId);
            }
        }

        // 6. Assemblies Mapping
        var rootAssemblyStepIds = new List<int>();
        if (options.ExportAssemblies)
        {
            // Use resolved parent links only: the native reader has already omitted missing parents and cycles.
            var subassemblies = assemblies
                .Where(asm => asm.ParentAssembly is { } parent && exportedAssemblies.Contains(parent))
                .ToLookup(asm => asm.ParentAssembly!.Id);
            var assemblyStepIds = new Dictionary<int, (int Product, int Placement, int PlacementIndex)>();
            var deferred = new List<(int AssemblyId, List<int> PartIds)>();
            foreach (var asm in assemblies)
            {
                int asmPlacementIndex = w.EntityCount;
                int asmPlacementId = w.Add("IFCLOCALPLACEMENT",
                    $"{StepWriter.Ref(storeyPlacementId)},{StepWriter.Ref(worldPlacement3dId)}");

                string asmGuid = asm.IfcGuid;
                string asmName = string.IsNullOrEmpty(asm.Name) ? $"Assembly_{asm.Id}" : asm.Name;
                string asmTag = asm.Id.ToString(CultureInfo.InvariantCulture);

                int asmStepId = w.Add("IFCELEMENTASSEMBLY",
                    $"{StepWriter.Str(asmGuid)},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(asmName)},$,$,{StepWriter.Ref(asmPlacementId)},$,{StepWriter.Str(asmTag)},.NOTDEFINED.,.NOTDEFINED.");
                assemblyStepIds.Add(asm.Id, (asmStepId, asmPlacementId, asmPlacementIndex));
                if (asm.ParentAssembly is not { } parent || !exportedAssemblies.Contains(parent))
                    rootAssemblyStepIds.Add(asmStepId);

                // Relate parts to this assembly
                var childPartStepIds = new List<int>();
                foreach (var childPart in asm.Parts
                    .Where(part => ReferenceEquals(model.FindPart(part.Id), part) && ReferenceEquals(part.Assembly, asm))
                    .DistinctBy(part => part.Id))
                {
                    if (partStepIds.TryGetValue(childPart.Id, out var child))
                    {
                        childPartStepIds.Add(child.Product);
                        // Assembly placements are identity transforms. Keep the part's relative axis
                        // (including the exact proxy anchor), but attach it to its aggregate parent.
                        w.ReplaceArgs(child.PlacementIndex,
                            $"{StepWriter.Ref(asmPlacementId)},{StepWriter.Ref(child.RelativePlacement)}");
                    }
                }

                // Children may appear later in the model. Defer only these aggregates, retaining
                // one relationship containing both direct parts and direct subassemblies.
                if (subassemblies.Contains(asm.Id))
                    deferred.Add((asm.Id, childPartStepIds));
                else
                    AddAssemblyAggregate(asmStepId, childPartStepIds);

                if (options.ExportProperties)
                {
                    WriteAssemblyProperties(w, asmStepId, asm, ownerHistoryId);
                }
            }

            foreach (var (assemblyId, partIds) in deferred)
            {
                var parent = assemblyStepIds[assemblyId];
                foreach (var childAssembly in subassemblies[assemblyId])
                {
                    var child = assemblyStepIds[childAssembly.Id];
                    partIds.Add(child.Product);
                    // Children may precede their parent in STEP order; patch the placement once both IDs are known.
                    w.ReplaceArgs(child.PlacementIndex,
                        $"{StepWriter.Ref(parent.Placement)},{StepWriter.Ref(worldPlacement3dId)}");
                }
                AddAssemblyAggregate(parent.Product, partIds);
            }

            void AddAssemblyAggregate(int parent, List<int> children)
            {
                if (children.Count > 0)
                    w.Add("IFCRELAGGREGATES",
                        $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,{StepWriter.Ref(parent)},{StepWriter.List(children.Select(StepWriter.Ref))}");
            }
        }

        // 7. Bolts Mapping
        var boltStepIds = new List<int>();
        if (options.ExportBolts)
        {
            foreach (var bolt in model.Bolts.Where(bolt => ReferenceEquals(model.FindBolt(bolt.Id), bolt)).DistinctBy(bolt => bolt.Id))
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
            foreach (var weld in model.Welds.Where(weld => ReferenceEquals(model.FindWeld(weld.Id), weld)).DistinctBy(weld => weld.Id))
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
        containedIds.AddRange(rootAssemblyStepIds);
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
        if (options.ExportGeometry) options.ReportGeometry?.Invoke((partCount, proxyBoxCount, missingBodyCount));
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

    // Null, with nothing written, when the axis or written box cannot define a shell.
    private static int? WritePartFacetedBrep(StepWriter w, ModelPoint p0, ModelPoint p1, string profile, double scale,
        bool exactStations, out ModelVector3D? localOrigin)
    {
        localOrigin = null;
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
        double x0 = Coordinate(p0.X);
        double y0 = Coordinate(p0.Y);
        double z0 = Coordinate(p0.Z);
        double x1 = Coordinate(p1.X);
        double y1 = Coordinate(p1.Y);
        double z1 = Coordinate(p1.Z);

        ModelVector3D[] corners =
        [
            new(x0 - perpX * hw - vX * hh, y0 - perpY * hw - vY * hh, z0 - perpZ * hw - vZ * hh),
            new(x0 + perpX * hw - vX * hh, y0 + perpY * hw - vY * hh, z0 + perpZ * hw - vZ * hh),
            new(x0 + perpX * hw + vX * hh, y0 + perpY * hw + vY * hh, z0 + perpZ * hw + vZ * hh),
            new(x0 - perpX * hw + vX * hh, y0 - perpY * hw + vY * hh, z0 - perpZ * hw + vZ * hh),
            new(x1 - perpX * hw - vX * hh, y1 - perpY * hw - vY * hh, z1 - perpZ * hw - vZ * hh),
            new(x1 + perpX * hw - vX * hh, y1 + perpY * hw - vY * hh, z1 + perpZ * hw - vZ * hh),
            new(x1 + perpX * hw + vX * hh, y1 + perpY * hw + vY * hh, z1 + perpZ * hw + vZ * hh),
            new(x1 - perpX * hw + vX * hh, y1 - perpY * hw + vY * hh, z1 - perpZ * hw + vZ * hh),
        ];
        foreach (var c in corners)
            if (!double.IsFinite(c.X) || !double.IsFinite(c.Y) || !double.IsFinite(c.Z))
                return null;

        // Check the actual written corners, not the unrounded box. Distinct cap planes alone do not
        // prevent a cap from rounding to a segment or losing one of its corners.
        var written = exactStations ? corners : corners.Select(c =>
            new ModelVector3D(Written(c.X), Written(c.Y), Written(c.Z))).ToArray();
        for (int i = 0; i < written.Length; i++)
            for (int j = i + 1; j < written.Length; j++)
                if (written[i] == written[j])
                    return null;
        var axis = new ModelVector3D(dirX, dirY, dirZ);
        if (!CapHasArea(0) || !CapHasArea(4)) return null;

        if (exactStations)
        {
            // Let consumers build the BREP close to zero before placing it. Subtract from the
            // validated corners so the world cap uses the same station as an adjacent sweep.
            var origin = new ModelVector3D(x0, y0, z0);
            for (int i = 0; i < corners.Length; i++)
            {
                var c = corners[i];
                var local = RelativeTo(c, origin);
                if (new ModelVector3D(origin.X + local.X, origin.Y + local.Y, origin.Z + local.Z) != c)
                    return null;
                corners[i] = local;
            }
            localOrigin = origin;
        }
        int[] pts = new int[8];
        for (int i = 0; i < corners.Length; i++)
        {
            var c = corners[i];
            pts[i] = exactStations ? AddExactPoint(w, c) : AddPoint(w, c.X, c.Y, c.Z);
        }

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

        // Match adjacent sweeps when this proxy replaces an extrusion that missed its station.
        double Coordinate(double value) => exactStations && scale != 1.0 ? value / 1000 : value * scale;

        bool CapHasArea(int offset)
        {
            for (int i = 0; i < 4; i++)
            {
                var a = written[offset + i];
                var b = RelativeTo(written[offset + (i + 1) % 4], a);
                var c = RelativeTo(written[offset + (i + 2) % 4], a);
                if (!(b.Cross(c).Dot(axis) > 0)) return false;
            }
            return true;
        }
    }

    // Circular stock uses its decoded centre and extrusion axis. The local profile represents a true circle,
    // including the through-hole of hollow stock; it does not replace the section with a tessellated box.
    private static int WriteRoundStock(StepWriter w, IfcRoundStock stock, int localZId)
    {
        int profileOrigin = w.Add("IFCCARTESIANPOINT", "(0.,0.)");
        int profilePlacement = w.Add("IFCAXIS2PLACEMENT2D", $"{StepWriter.Ref(profileOrigin)},$");
        string args = $".AREA.,$,{StepWriter.Ref(profilePlacement)},{StepWriter.RealExact(stock.Radius)}";
        int profile = stock.WallThickness is double wall
            ? w.Add("IFCCIRCLEHOLLOWPROFILEDEF", $"{args},{StepWriter.RealExact(wall)}")
            : w.Add("IFCCIRCLEPROFILEDEF", args);

        int origin = w.Add("IFCCARTESIANPOINT", Vector(stock.Origin));
        int axis = w.Add("IFCDIRECTION", Vector(stock.Axis));
        int reference = w.Add("IFCDIRECTION", Vector(stock.Reference));
        int placement = w.Add("IFCAXIS2PLACEMENT3D",
            $"{StepWriter.Ref(origin)},{StepWriter.Ref(axis)},{StepWriter.Ref(reference)}");
        return w.Add("IFCEXTRUDEDAREASOLID",
            $"{StepWriter.Ref(profile)},{StepWriter.Ref(placement)},{StepWriter.Ref(localZId)},{StepWriter.RealExact(stock.Depth)}");

        static string Vector(ModelVector3D point) =>
            StepWriter.List(StepWriter.RealExact(point.X), StepWriter.RealExact(point.Y), StepWriter.RealExact(point.Z));
    }

    private static int? WriteRectangularFacetedBrep(StepWriter w, ModelRectangularMemberGeometry member, double scale)
    {
        double h = member.Section.Height / 2, b = member.Section.Width / 2;
        ProfileCatalogPoint[] corners = [new(-b, -h), new(b, -h), new(b, h), new(-b, h)];
        var outline = new ProfileCatalogOutline(new(member.Section.Height, member.Section.Width), corners, [], null);
        return WriteOutlineFacetedBrep(w, new(outline, member.StartCenter, member.EndCenter, member.Axis,
            member.WidthAxis, member.HeightAxis), scale, requirePrecision: true);
    }

    // A straight extrusion of a polygonal outline. Null, with nothing written, for an outline with holes or arcs,
    // or with a corner that is not finite. With requirePrecision also null when the placed section or span collapses
    // at the precision of the written representation.
    private static int? WriteOutlineFacetedBrep(StepWriter w, ModelCatalogOutlineMemberGeometry member, double scale,
        bool requirePrecision = false)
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
        var boundary = new ProfileCatalogPoint[count];
        for (int i = 0; i < count; i++)
            boundary[i] = outline.Boundary[forward ? i : count - 1 - i];
        if (!SurvivesRepresentation(member, boundary, scale, requirePrecision))
            return null;

        var start = new int[count];
        var end = new int[count];
        for (int i = 0; i < count; i++)
        {
            var point = boundary[i];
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

    // Checks that the placed corners are finite and, with requirePrecision, that they and the extrusion span survive
    // rounding to the coordinates StepWriter.Real writes. Parametric outlines keep edges shorter than the precision.
    private static bool SurvivesRepresentation(ModelCatalogOutlineMemberGeometry member,
        IReadOnlyList<ProfileCatalogPoint> boundary, double scale, bool requirePrecision)
    {
        ModelVector3D x = member.SectionXAxis, y = member.SectionYAxis;
        int count = boundary.Count;
        var start = new ModelVector3D[count];
        var end = new ModelVector3D[count];
        for (int i = 0; i < count; i++)
        {
            if (!TryWrittenPoint(member.StartOrigin, boundary[i], x, y, scale, out start[i]) ||
                !TryWrittenPoint(member.EndOrigin, boundary[i], x, y, scale, out end[i]))
                return false;
        }
        if (!requirePrecision)
            return true;

        for (int i = 0; i < count; i++)
        {
            if (!(Distance(start[i], end[i]) > RepresentationPrecision))
                return false;
        }

        // Rounding depends on each cap's origin, so one cap can collapse while the other survives.
        return CapSurvives(start, x, y, member.Axis) && CapSurvives(end, x, y, member.Axis);
    }

    private static bool CapSurvives(ModelVector3D[] cap, ModelVector3D x, ModelVector3D y, ModelVector3D axis)
    {
        ModelVector3D first = cap[0];
        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        double area = 0;
        for (int i = 0; i < cap.Length; i++)
        {
            var next = cap[(i + 1) % cap.Length];
            if (!(Distance(cap[i], next) > RepresentationPrecision))
                return false;

            var a = RelativeTo(cap[i], first);
            var b = RelativeTo(next, first);
            // Cross the written offsets before projecting so a line does not gain area from projecting its points.
            area += a.Cross(b).Dot(axis);
            double ax = a.Dot(x), ay = a.Dot(y);
            minX = Math.Min(minX, ax);
            maxX = Math.Max(maxX, ax);
            minY = Math.Min(minY, ay);
            maxY = Math.Max(maxY, ay);
        }
        return maxX - minX > RepresentationPrecision && maxY - minY > RepresentationPrecision &&
            area > 0;
    }

    private static bool TryWrittenPoint(ModelVector3D origin, ProfileCatalogPoint point,
        ModelVector3D x, ModelVector3D y, double scale, out ModelVector3D written)
    {
        double px = (origin.X + x.X * point.X + y.X * point.Y) * scale;
        double py = (origin.Y + x.Y * point.X + y.Y * point.Y) * scale;
        double pz = (origin.Z + x.Z * point.X + y.Z * point.Y) * scale;
        if (!double.IsFinite(px) || !double.IsFinite(py) || !double.IsFinite(pz))
        {
            written = default;
            return false;
        }
        written = new(Written(px), Written(py), Written(pz));
        return true;
    }

    private static double Written(double value)
    {
        string text = StepWriter.Real(value);
        if (text.EndsWith('.')) text += "0";
        return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static ModelVector3D RelativeTo(ModelVector3D point, ModelVector3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);

    private static double Distance(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z);

    private static int AddPoint(StepWriter w, double x, double y, double z) =>
        w.Add("IFCCARTESIANPOINT", StepWriter.List(StepWriter.Real(x), StepWriter.Real(y), StepWriter.Real(z)));

    private static int AddExactPoint(StepWriter w, ModelVector3D point) =>
        w.Add("IFCCARTESIANPOINT", StepWriter.List(StepWriter.RealExact(point.X), StepWriter.RealExact(point.Y), StepWriter.RealExact(point.Z)));

    private static int CreateFace(StepWriter w, params int[] points)
    {
        int loopId = w.Add("IFCPOLYLOOP", StepWriter.List(points.Select(StepWriter.Ref)));
        int boundId = w.Add("IFCFACEOUTERBOUND", $"{StepWriter.Ref(loopId)},.T.");
        return w.Add("IFCFACE", StepWriter.List(StepWriter.Ref(boundId)));
    }

    private static void WritePartProperties(StepWriter w, int partStepId, ModelPart part, int ownerHistoryId, double scale)
    {
        var properties = new TeklaPropertySet();
        properties.Label("PartMark", part.Mark);
        properties.Label("Profile", part.Profile);
        properties.Label("Material", part.Material);
        properties.Label("Finish", part.Finish);
        properties.Integer("Class", part.Class);
        properties.Integer("Phase", part.Phase);
        if (part.Length > 0) properties.Length("Length", part.Length * scale);
        properties.Custom(part.StringAttributes, part.NumericAttributes);
        properties.Write(w, partStepId, ownerHistoryId, "Tekla_PartAttributes");
    }

    private static void WriteAssemblyProperties(StepWriter w, int asmStepId, ModelAssembly asm, int ownerHistoryId)
    {
        var properties = new TeklaPropertySet();
        properties.Label("AssemblyMark", $"{asm.Prefix}{asm.PositionNumber}");
        properties.Label("Prefix", asm.Prefix);
        properties.Integer("StartNumber", asm.StartNumber);
        properties.Integer("PositionNumber", asm.PositionNumber);
        properties.Integer("Class", asm.Class);
        properties.Integer("Phase", asm.Phase);
        properties.Integer("AssemblyType", asm.AssemblyType);
        properties.Custom(asm.StringAttributes, asm.NumericAttributes);
        properties.Write(w, asmStepId, ownerHistoryId, "Tekla_AssemblyAttributes");
    }

    private static void WriteBoltProperties(StepWriter w, int boltStepId, ModelBolt bolt, int ownerHistoryId)
    {
        var properties = new TeklaPropertySet();
        properties.Integer("HoleCount", bolt.Holes.Count);
        properties.Integer("PositionCount", bolt.Positions.Count);
        properties.Integer("Phase", bolt.Phase);
        properties.Custom(bolt.StringAttributes, includeEmptyText: true);
        properties.Write(w, boltStepId, ownerHistoryId, "Tekla_BoltAttributes");
    }

    private static void WriteWeldProperties(StepWriter w, int weldStepId, ModelWeld weld, int ownerHistoryId)
    {
        var properties = new TeklaPropertySet();
        properties.Integer("CommonAttrId", weld.CommonAttrId);
        properties.Integer("Phase", weld.Phase);
        properties.Custom(weld.StringAttributes, includeEmptyText: true);
        properties.Write(w, weldStepId, ownerHistoryId, "Tekla_WeldAttributes");
    }

    private sealed class TeklaPropertySet
    {
        private readonly List<(string Name, string Nominal, string Kind)> _entries = [];

        public void Label(string name, string? value, bool includeEmpty = false)
        {
            if (includeEmpty || !string.IsNullOrEmpty(value))
                _entries.Add((name, $"IFCLABEL({StepWriter.Str(value)})", "text"));
        }

        public void Integer(string name, int value) => _entries.Add((name, $"IFCINTEGER({value})", "integer"));

        public void Length(string name, double value) => _entries.Add((name, $"IFCLENGTHMEASURE({StepWriter.RealExact(value)})", "length"));

        public void Custom(IReadOnlyDictionary<string, string> text, IReadOnlyDictionary<string, double>? numeric = null,
            bool includeEmptyText = false)
        {
            foreach (var (name, value) in text) Label(name, value, includeEmptyText);
            if (numeric is not null)
                foreach (var (name, value) in numeric) _entries.Add((name, $"IFCREAL({StepWriter.RealExact(value)})", "number"));
        }

        public void Write(StepWriter w, int product, int ownerHistoryId, string setName)
        {
            if (_entries.Count == 0) return;
            // Reserve original names before adding any suffix, so an unrelated UDA never loses its name.
            var reserved = _entries.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
            var emitted = new HashSet<string>(StringComparer.Ordinal);
            var ids = new List<int>(_entries.Count);
            foreach (var (name, nominal, kind) in _entries)
            {
                string unique = name;
                if (!emitted.Add(unique))
                {
                    unique = $"{name} [{kind}]";
                    int suffix = 2;
                    while (!reserved.Add(unique))
                        unique = FormattableString.Invariant($"{name} [{kind} {suffix++}]");
                    emitted.Add(unique);
                }
                ids.Add(w.Add("IFCPROPERTYSINGLEVALUE", $"{StepWriter.Str($"Tekla_{unique}")},$,{nominal},$"));
            }
            int psetId = w.Add("IFCPROPERTYSET",
                $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},{StepWriter.Str(setName)},$,{StepWriter.List(ids.Select(StepWriter.Ref))}");
            w.Add("IFCRELDEFINESBYPROPERTIES",
                $"{StepWriter.Str(IfcGuid.NewGuid())},{StepWriter.Ref(ownerHistoryId)},$,$,({StepWriter.Ref(product)}),{StepWriter.Ref(psetId)}");
        }
    }
}
