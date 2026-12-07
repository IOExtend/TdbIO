using System.Globalization;
using System.Text;
using System.Text.Json;

namespace TdbIO.Internal;

internal static partial class ModelJsonWriter
{
    public static string ToJson(TeklaModel model, bool indented, bool includeProjectMetadata)
    {
        using var stream = new MemoryStream();
        Write(model, stream, indented, includeProjectMetadata);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    public static void Write(TeklaModel model, Stream stream, bool indented, bool includeProjectMetadata)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(stream);

        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        Write(model, writer, includeProjectMetadata);
    }

    public static void Write(TeklaModel model, Utf8JsonWriter writer, bool includeProjectMetadata)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStartObject();

        writer.WriteString("modelGuid", model.ModelGuid.ToString("D"));
        writer.WriteString("version", model.Document.Version);
        if (includeProjectMetadata) WriteProjectMetadata(writer, model);

        writer.WriteStartObject("counts");
        writer.WriteNumber("assemblies", model.Assemblies.Count);
        writer.WriteNumber("parts", model.Parts.Count);
        writer.WriteNumber("bolts", model.Bolts.Count);
        writer.WriteNumber("welds", model.Welds.Count);
        if (model.Reinforcements.Count > 0) writer.WriteNumber("reinforcements", model.Reinforcements.Count);
        if (model.ReinforcementSplices.Count > 0) writer.WriteNumber("reinforcementSplices", model.ReinforcementSplices.Count);
        if (model.GeneratedReinforcementGroups.Count > 0)
            writer.WriteNumber("generatedReinforcementGroups", model.GeneratedReinforcementGroups.Count);
        if (model.RebarLegSurfaces.Count > 0) writer.WriteNumber("rebarLegSurfaces", model.RebarLegSurfaces.Count);
        if (model.RebarModifiers.Count > 0) writer.WriteNumber("rebarModifiers", model.RebarModifiers.Count);
        if (model.PourObjects.Count > 0) writer.WriteNumber("pourObjects", model.PourObjects.Count);
        if (model.PourUnits.Count > 0) writer.WriteNumber("pourUnits", model.PourUnits.Count);
        writer.WriteNumber("objects", model.Objects.Count);
        writer.WriteEndObject();

        WritePlaneOperations(writer, model.PlaneOperations);
        WriteComponents(writer, model);

        // Assemblies
        writer.WriteStartArray("assemblies");
        foreach (var a in model.Assemblies)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", a.Id);
            writer.WriteString("guid", a.Guid.ToString("D"));
            writer.WriteString("name", a.Name);
            writer.WriteString("mark", $"{a.Prefix}{a.PositionNumber}");
            writer.WriteString("prefix", a.Prefix);
            writer.WriteNumber("startNumber", a.StartNumber);
            writer.WriteNumber("positionNumber", a.PositionNumber);
            writer.WriteNumber("assemblyType", a.AssemblyType);
            writer.WriteNumber("class", a.Class);
            writer.WriteNumber("phase", a.Phase);

            if (a.ParentAssemblyId is int parentId) writer.WriteNumber("parentAssemblyId", parentId);
            if (a.Subassemblies.Count > 0)
            {
                writer.WriteStartArray("subassemblyIds");
                foreach (var child in a.Subassemblies) writer.WriteNumberValue(child.Id);
                writer.WriteEndArray();
            }

            if (a.MainPart != null) writer.WriteNumber("mainPartId", a.MainPart.Id);
            else writer.WriteNull("mainPartId");
            if (a.MainObjectId is int mainObjectId && a.MainPart is null)
                writer.WriteNumber("mainObjectId", mainObjectId);
            if (a.Reinforcements.Count > 0)
            {
                writer.WriteStartArray("reinforcementIds");
                foreach (var reinforcement in a.Reinforcements) writer.WriteNumberValue(reinforcement.Id);
                writer.WriteEndArray();
            }

            writer.WriteStartArray("secondaryPartIds");
            foreach (var s in a.Secondaries) writer.WriteNumberValue(s.Id);
            writer.WriteEndArray();

            writer.WriteStartArray("partIds");
            foreach (var p in a.Parts) writer.WriteNumberValue(p.Id);
            writer.WriteEndArray();

            writer.WriteStartArray("boltIds");
            foreach (var b in a.Bolts) writer.WriteNumberValue(b.Id);
            writer.WriteEndArray();

            writer.WriteStartArray("weldIds");
            foreach (var w in a.Welds) writer.WriteNumberValue(w.Id);
            writer.WriteEndArray();

            WriteAttributes(writer, a);

            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        // Parts
        writer.WriteStartArray("parts");
        foreach (var p in model.Parts)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", p.Id);
            writer.WriteString("guid", p.Guid.ToString("D"));
            writer.WriteString("name", p.Name);
            writer.WriteString("profile", p.Profile);
            if (p.CatalogShapeId is { } shapeId) writer.WriteString("catalogShapeId", shapeId);
            writer.WriteString("material", p.Material);
            writer.WriteString("mark", p.Mark);
            writer.WriteString("prefix", p.Prefix);
            writer.WriteNumber("startNumber", p.StartNumber);
            writer.WriteNumber("positionNumber", p.PositionNumber);
            if (p.FabricationPositionNumber is long fabricationPosition)
                writer.WriteNumber("fabricationPositionNumber", fabricationPosition);
            writer.WriteNumber("class", p.Class);
            writer.WriteString("finish", p.Finish);
            WriteFiniteNumber(writer, "length", p.Length, p.LengthOffset);
            writer.WriteNumber("phase", p.Phase);

            if (p.AssemblyId.HasValue) writer.WriteNumber("assemblyId", p.AssemblyId.Value);
            else writer.WriteNull("assemblyId");

            writer.WriteBoolean("isMainPart", p.IsMainPart);

            if (p.StartPoint.HasValue) WritePoint(writer, "startPoint", p.StartPoint.Value);
            else writer.WriteNull("startPoint");

            if (p.EndPoint.HasValue) WritePoint(writer, "endPoint", p.EndPoint.Value);
            else writer.WriteNull("endPoint");

            if (p.CoordinateSystem.HasValue)
            {
                var cs = p.CoordinateSystem.Value;
                writer.WriteStartObject("coordinateSystem");
                writer.WriteNumber("id", cs.Id);
                long csOff = cs.Offset;
                WriteFiniteNumber(writer, "x", cs.X, csOff > 0 ? csOff + 8 : 0);
                WriteFiniteNumber(writer, "y", cs.Y, csOff > 0 ? csOff + 16 : 0);
                WriteFiniteNumber(writer, "z", cs.Z, csOff > 0 ? csOff + 24 : 0);
                WriteFiniteNumber(writer, "length", cs.Length, csOff > 0 ? csOff + 32 : 0);
                writer.WriteEndObject();
            }
            else writer.WriteNull("coordinateSystem");

            if (p.LocalFrame is { } frame)
            {
                writer.WriteStartObject("localFrame");
                WriteVector(writer, "origin", frame.Origin);
                writer.WriteNumber("axesId", frame.Axes.Id);
                WriteVector(writer, "firstDirection", frame.Axes.FirstDirection);
                WriteVector(writer, "secondDirection", frame.Axes.SecondDirection);
                writer.WriteEndObject();
            }

            if (p.HasDefaultPositioning)
                writer.WriteBoolean("hasDefaultPositioning", true);

            if (p.ISectionPlacement is { } placement)
            {
                writer.WriteStartObject("iSectionPlacement");
                writer.WriteNumber("heightFactor", placement.HeightFactor);
                writer.WriteNumber("widthFactor", placement.WidthFactor);
                writer.WriteEndObject();
            }

            if (p.TaperedISection is { } taperedI)
            {
                writer.WriteStartObject("taperedISection");
                writer.WriteNumber("startHeight", taperedI.StartHeight);
                writer.WriteNumber("endHeight", taperedI.EndHeight);
                writer.WriteNumber("webThickness", taperedI.WebThickness);
                writer.WriteNumber("flangeThickness", taperedI.FlangeThickness);
                writer.WriteNumber("flangeWidth", taperedI.FlangeWidth);
                writer.WriteNumber("lowerFlangeOffset", taperedI.LowerFlangeOffset);
                writer.WriteEndObject();
            }

            if (p.RoundSection is { } roundSection)
            {
                writer.WriteStartObject("roundSection");
                writer.WriteNumber("outerDiameter", roundSection.OuterDiameter);
                writer.WriteNumber("innerDiameter", roundSection.InnerDiameter);
                if (p.RoundSectionDepthOffset is double roundDepth)
                    writer.WriteNumber("depthOffset", roundDepth);
                writer.WriteEndObject();
            }

            if (p.AngleSection is { } angle)
            {
                writer.WriteStartObject("angleSection");
                writer.WriteNumber("height", angle.Height);
                writer.WriteNumber("width", angle.Width);
                writer.WriteNumber("thickness", angle.Thickness);
                writer.WriteEndObject();
            }

            if (p.AngleSectionPlacement is { } anglePlacement)
            {
                writer.WriteStartObject("angleSectionPlacement");
                writer.WriteNumber("startOffset", anglePlacement.StartOffset);
                writer.WriteNumber("endOffset", anglePlacement.EndOffset);
                writer.WriteNumber("heightOffset", anglePlacement.HeightOffset);
                writer.WriteNumber("widthOffset", anglePlacement.WidthOffset);
                writer.WriteEndObject();
            }

            if (p.RectangularSection is { } rectangle)
                WriteRectangularSection(writer, "rectangularSection", rectangle);

            if (p.TaperedRectangularSection is { } tapered)
            {
                writer.WriteStartObject("taperedRectangularSection");
                WriteRectangularSection(writer, "start", tapered.Start);
                WriteRectangularSection(writer, "end", tapered.End);
                writer.WriteEndObject();
            }

            if (p.RectangularSectionPlacement is { } rectangularPlacement)
            {
                writer.WriteStartObject("rectangularSectionPlacement");
                writer.WriteNumber("startOffset", rectangularPlacement.StartOffset);
                writer.WriteNumber("endOffset", rectangularPlacement.EndOffset);
                writer.WriteNumber("heightOffset", rectangularPlacement.HeightOffset);
                writer.WriteNumber("widthOffset", rectangularPlacement.WidthOffset);
                writer.WriteEndObject();
            }

            if (p.PolybeamRectangularPlacement is { } sweptPlacement)
            {
                writer.WriteStartObject("polybeamRectangularPlacement");
                writer.WriteNumber("heightOffset", sweptPlacement.HeightOffset);
                writer.WriteNumber("radialOffset", sweptPlacement.RadialOffset);
                writer.WriteEndObject();
            }

            if (p.ChannelSectionPlacement is { } channelPlacement)
            {
                writer.WriteStartObject("channelSectionPlacement");
                writer.WriteNumber("heightFactor", channelPlacement.HeightFactor);
                writer.WriteEndObject();
            }

            if (p.IsCuttingOperand)
                writer.WriteBoolean("isCuttingOperand", true);

            if (p.GeometryOperations.Count != 0)
            {
                writer.WriteStartArray("geometryOperations");
                foreach (var operation in p.GeometryOperations)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("relationId", operation.Relation.Id);
                    writer.WriteNumber("typeCode", operation.Relation.Type);
                    writer.WriteNumber("operandId", operation.Operand.Id);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }

            if (p.StoredGeometry is { } geometry)
                WritePartGeometry(writer, geometry);
            if (p.PolybeamPath is { } path)
                WritePolybeamPath(writer, path);

            if (p.CenteredPlateGeometry is { } plate)
                WritePlateGeometry(writer, plate);
            if (p.BentPlateGeometry is { } bentPlate)
                WriteBentPlateGeometry(writer, bentPlate);
            if (p.HasOverlappingBentPlateFold)
                writer.WriteBoolean("overlappingBentPlateFold", true);
            if (p.FlaredFootingGeometry is { } footing)
                WriteFlaredFootingGeometry(writer, footing);

            writer.WriteStartArray("boltIds");
            foreach (var b in p.Bolts) writer.WriteNumberValue(b.Id);
            writer.WriteEndArray();

            writer.WriteStartArray("weldIds");
            foreach (var w in p.Welds) writer.WriteNumberValue(w.Id);
            writer.WriteEndArray();

            WriteAttributes(writer, p);

            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        // Bolts
        writer.WriteStartArray("bolts");
        foreach (var b in model.Bolts)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", b.Id);
            writer.WriteString("guid", b.Guid.ToString("D"));
            writer.WriteNumber("phase", b.Phase);

            if (b.AssemblyId.HasValue) writer.WriteNumber("assemblyId", b.AssemblyId.Value);
            else writer.WriteNull("assemblyId");

            if (b.FirstPoint.HasValue) WritePoint(writer, "firstPoint", b.FirstPoint.Value);
            else writer.WriteNull("firstPoint");

            if (b.SecondPoint.HasValue) WritePoint(writer, "secondPoint", b.SecondPoint.Value);
            else writer.WriteNull("secondPoint");

            writer.WriteStartArray("connectedPartIds");
            foreach (var cp in b.ConnectedParts) writer.WriteNumberValue(cp.Id);
            writer.WriteEndArray();

            writer.WriteStartArray("holes");
            foreach (var h in b.Holes)
            {
                writer.WriteStartObject();
                writer.WriteNumber("no", h.No);
                writer.WriteNumber("partId", h.PartId);
                long hOff = h.Offset;
                WriteFiniteNumber(writer, "pointZ", h.PointZ, hOff > 0 ? hOff + 16 : 0);
                WriteFiniteNumber(writer, "length", h.Length, hOff > 0 ? hOff + 24 : 0);
                writer.WriteNumber("longHoleDir", h.LongHoleDir);
                writer.WriteNumber("longHoleType", h.LongHoleType);
                WriteFiniteNumber(writer, "shorteningLength", h.ShorteningLength, hOff > 0 ? hOff + 40 : 0);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("positions");
            foreach (var pos in b.Positions)
            {
                writer.WriteStartObject();
                long posOff = pos.Offset;
                WriteFiniteNumber(writer, "x", pos.X, posOff > 0 ? posOff + 8 : 0);
                WriteFiniteNumber(writer, "y", pos.Y, posOff > 0 ? posOff + 16 : 0);
                WriteFiniteNumber(writer, "z", pos.Z, posOff > 0 ? posOff + 24 : 0);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            WriteAttributes(writer, b);

            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        // Welds
        writer.WriteStartArray("welds");
        foreach (var w in model.Welds)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", w.Id);
            writer.WriteString("guid", w.Guid.ToString("D"));
            writer.WriteNumber("phase", w.Phase);
            writer.WriteNumber("commonAttrId", w.CommonAttrId);
            if (w.StoredWelding is { } stored)
            {
                writer.WriteNumber("seam1Id", stored.Seam1Id);
                writer.WriteNumber("seam2Id", stored.Seam2Id);
                writer.WriteNumber("compoundSeam1Id", stored.CompoundSeam1Id);
                writer.WriteNumber("compoundSeam2Id", stored.CompoundSeam2Id);
            }
            WriteWeldSeamAttributes(writer, "seam1Attributes", w.StoredSeam1Attributes);
            WriteWeldSeamAttributes(writer, "seam2Attributes", w.StoredSeam2Attributes);
            if (w.StoredCommonAttributes is { } common)
            {
                writer.WriteStartObject("commonAttributes");
                writer.WriteNumber("referenceTextId", common.ReferenceTextId);
                if (w.ReferenceText is { } text) writer.WriteString("referenceText", text);
                WriteVector(writer, "storedDirection", common.StoredDirection);
                writer.WriteEndObject();
            }

            if (w.AssemblyId.HasValue) writer.WriteNumber("assemblyId", w.AssemblyId.Value);
            else writer.WriteNull("assemblyId");

            if (w.ParentId.HasValue) writer.WriteNumber("parentId", w.ParentId.Value);
            else writer.WriteNull("parentId");

            writer.WriteStartArray("connectedPartIds");
            foreach (var cp in w.ConnectedParts) writer.WriteNumberValue(cp.Id);
            writer.WriteEndArray();

            if (w.ReferenceSegment is { } segment)
                WriteWeldSegment(writer, "referenceSegment", segment);
            if (w.CoordinateSegment is { } coordinateSegment)
                WriteWeldSegment(writer, "coordinateSegment", coordinateSegment);
            if (w.SeamPath is { } path)
            {
                writer.WriteStartObject("seamPath");
                writer.WriteNumber("recordId", path.RecordId);
                writer.WriteNumber("seamCode", path.SeamCode);
                writer.WriteStartArray("points");
                foreach (var point in path.Points)
                    WriteVector(writer, null, point);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            if (w.SeamSegments.Count > 0)
            {
                writer.WriteStartArray("seamSegments");
                foreach (var seam in w.SeamSegments)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("recordId", seam.RecordId);
                    writer.WriteNumber("seamCode", seam.SeamCode);
                    WriteVector(writer, "start", seam.Segment.Start);
                    WriteVector(writer, "end", seam.Segment.End);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }

            WriteAttributes(writer, w);

            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        WriteReinforcements(writer, model.Reinforcements);
        WriteReinforcementSplices(writer, model.ReinforcementSplices);
        WriteGeneratedReinforcementGroups(writer, model.GeneratedReinforcementGroups);
        WriteRebarLegSurfaces(writer, model.RebarLegSurfaces);
        WriteRebarModifiers(writer, model.RebarModifiers);
        WritePourObjects(writer, model.PourObjects);
        WritePourUnits(writer, model.PourUnits);
        writer.WriteEndObject();
    }

    private static void WriteWeldSeamAttributes(Utf8JsonWriter writer, string propertyName, WeldSeamAttrRow? attributes)
    {
        if (attributes is not { } seam) return;

        writer.WriteStartObject(propertyName);
        writer.WriteNumber("size", seam.Size);
        writer.WriteNumber("typeCode", seam.TypeCode);
        writer.WriteEndObject();
    }

    private static void WriteWeldSegment(Utf8JsonWriter writer, string name, ModelWeldSegment segment)
    {
        writer.WriteStartObject(name);
        WriteVector(writer, "start", segment.Start);
        WriteVector(writer, "end", segment.End);
        writer.WriteEndObject();
    }

    private static void WritePourObjects(Utf8JsonWriter writer, IReadOnlyList<ModelPourObject> pours)
    {
        if (pours.Count == 0) return;
        writer.WriteStartArray("pourObjects");
        foreach (var pour in pours)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", pour.Id);
            writer.WriteString("guid", pour.Guid.ToString("D"));
            if (pour.Class is int @class) writer.WriteNumber("class", @class);
            if (pour.PourType is string type) writer.WriteString("pourType", type);
            if (pour.PourUnitId is int unitId) writer.WriteNumber("pourUnitId", unitId);
            writer.WriteStartArray("relatedObjectIds");
            foreach (int id in pour.RelatedObjectIds) writer.WriteNumberValue(id);
            writer.WriteEndArray();
            WriteAttributes(writer, pour);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WritePourUnits(Utf8JsonWriter writer, IReadOnlyList<ModelPourUnit> units)
    {
        if (units.Count == 0) return;
        writer.WriteStartArray("pourUnits");
        foreach (var unit in units)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", unit.Id);
            writer.WriteString("guid", unit.Guid.ToString("D"));
            if (unit.PourObjectId is int pourId) writer.WriteNumber("pourObjectId", pourId);
            WriteAttributes(writer, unit);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteRebarModifiers(Utf8JsonWriter writer, IReadOnlyList<ModelRebarModifier> modifiers)
    {
        if (modifiers.Count == 0) return;
        writer.WriteStartArray("rebarModifiers");
        foreach (var modifier in modifiers)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", modifier.Id);
            writer.WriteString("guid", modifier.Guid.ToString("D"));
            writer.WriteNumber("subtype", modifier.Subtype);
            if (modifier.PointListId is int pointListId) writer.WriteNumber("pointListId", pointListId);
            if (modifier.EndDetailHookSettingsId is int hookSettingsId)
                writer.WriteNumber("endDetailHookSettingsId", hookSettingsId);
            if (modifier.StoredEndDetailHookSettings is { } hook)
            {
                writer.WriteStartObject("endDetailHookSettings");
                if (hook.AngleDegrees is double angle) writer.WriteNumber("angleDegrees", angle);
                if (hook.InnerRadius is double radius) writer.WriteNumber("innerRadius", radius);
                if (hook.StraightLength is double length) writer.WriteNumber("straightLength", length);
                if (hook.Field48 is double field48) writer.WriteNumber("field48", field48);
                writer.WriteEndObject();
            }
            if (modifier.SplitterSettingsId is int splitterSettingsId)
                writer.WriteNumber("splitterSettingsId", splitterSettingsId);
            if (modifier.StoredSplitterSettings is { } settings)
            {
                writer.WriteStartObject("splitterSettings");
                writer.WriteNumber("lapLength", settings.LapLength);
                writer.WriteNumber("lapSideCode", settings.LapSideCode);
                writer.WriteNumber("staggerTypeCode", settings.StaggerTypeCode);
                writer.WriteNumber("staggerOffset", settings.StaggerOffset);
                writer.WriteEndObject();
            }
            if (modifier.ModelLine.Count > 0)
            {
                writer.WriteStartArray("modelLine");
                foreach (var point in modifier.ModelLine) WriteVector(writer, null, point);
                writer.WriteEndArray();
            }
            WriteAttributes(writer, modifier);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteRebarLegSurfaces(Utf8JsonWriter writer, IReadOnlyList<ModelRebarLegSurface> surfaces)
    {
        if (surfaces.Count == 0) return;
        writer.WriteStartArray("rebarLegSurfaces");
        foreach (var surface in surfaces)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", surface.Id);
            writer.WriteString("guid", surface.Guid.ToString("D"));
            if (surface.ParentPartId is int parentPartId) writer.WriteNumber("parentPartId", parentPartId);
            if (surface.LayerNumber is int layerNumber) writer.WriteNumber("layerNumber", layerNumber);
            if (surface.PickId is int pickId) writer.WriteNumber("pickId", pickId);
            if (surface.StoredPick is { } pick)
            {
                writer.WriteStartObject("storedPick");
                WriteVector(writer, "point", pick.Point);
                WriteVector(writer, "normal", pick.Normal);
                writer.WriteEndObject();
            }
            WriteAttributes(writer, surface);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteReinforcementSplices(Utf8JsonWriter writer, IReadOnlyList<ModelReinforcementSplice> splices)
    {
        if (splices.Count == 0) return;
        writer.WriteStartArray("reinforcementSplices");
        foreach (var splice in splices)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", splice.Id);
            writer.WriteString("guid", splice.Guid.ToString("D"));
            if (splice.StoredSplice is { } stored)
            {
                writer.WriteNumber("firstReinforcementId", stored.FirstReinforcementId);
                writer.WriteNumber("secondReinforcementId", stored.SecondReinforcementId);
                writer.WriteNumber("spliceTypeCode", stored.SpliceTypeCode);
                WriteFiniteNumber(writer, "lapLength", stored.LapLength, splice.StoredSpliceOffset + 24);
                writer.WriteNumber("field12", stored.Field12);
                writer.WriteNumber("field16", stored.Field16);
                WriteFiniteNumber(writer, "field32", stored.Field32, splice.StoredSpliceOffset + 32);
                WriteFiniteNumber(writer, "field40", stored.Field40, splice.StoredSpliceOffset + 40);
                writer.WriteNumber("field48", stored.Field48);
            }
            WriteAttributes(writer, splice);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteReinforcements(Utf8JsonWriter writer, IReadOnlyList<ModelReinforcement> reinforcements)
    {
        if (reinforcements.Count == 0) return;
        writer.WriteStartArray("reinforcements");
        foreach (var reinforcement in reinforcements)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", reinforcement.Id);
            writer.WriteString("guid", reinforcement.Guid.ToString("D"));
            writer.WriteNumber("type", reinforcement.Type);
            writer.WriteNumber("subtype", reinforcement.Subtype);
            if (reinforcement.Class is int @class) writer.WriteNumber("class", @class);
            if (reinforcement.Grade is { } grade) writer.WriteString("grade", grade);
            if (reinforcement.Size is { } size) writer.WriteString("size", size);
            if (reinforcement.StoredSubtype9Definition?.Attributes is { } setAttributes)
            {
                if (setAttributes.Name is { } name) writer.WriteString("name", name);
                writer.WriteNumber("bendingRadius", setAttributes.BendingRadius);
            }
            if (reinforcement.StoredBarOffsets is { } offsets)
            {
                writer.WriteStartObject("storedBarOffsets");
                if (offsets.AtDepth is double depth) writer.WriteNumber("atDepth", depth);
                if (offsets.Start is double start) writer.WriteNumber("start", start);
                if (offsets.End is double end) writer.WriteNumber("end", end);
                writer.WriteEndObject();
            }
            if (reinforcement.IsStraightBar) writer.WriteBoolean("isStraightBar", true);
            writer.WriteNumber("phase", reinforcement.Phase);
            if (reinforcement.ParentId is int parentId) writer.WriteNumber("parentId", parentId);
            else writer.WriteNull("parentId");
            if (reinforcement.AssemblyId is int assemblyId) writer.WriteNumber("assemblyId", assemblyId);
            else writer.WriteNull("assemblyId");
            if (reinforcement.HostId is int hostId) writer.WriteNumber("hostId", hostId);
            else writer.WriteNull("hostId");
            if (reinforcement.LegSurfaceIds.Count > 0) WriteIds(writer, "legSurfaceIds", reinforcement.LegSurfaceIds);
            if (reinforcement.ModifierIds.Count > 0) WriteIds(writer, "modifierIds", reinforcement.ModifierIds);
            if (reinforcement.StoredSubtype9Associations is { } associations)
            {
                writer.WriteStartObject("storedSubtype9Associations");
                WriteIds(writer, "relatedSetIds", associations.RelatedSetIds);
                WriteIds(writer, "partIds", associations.PartIds);
                writer.WriteEndObject();
            }

            WriteReinforcementNumbering(writer, reinforcement.Numbering);

            if (reinforcement.ReferencePath.Count > 0)
            {
                writer.WriteStartArray("referencePath");
                foreach (ModelVector3D point in reinforcement.ReferencePath) WriteVector(writer, null, point);
                writer.WriteEndArray();
            }

            if (reinforcement.BendRadii.Count > 0)
            {
                writer.WriteStartArray("bendRadii");
                foreach (double radius in reinforcement.BendRadii) writer.WriteNumberValue(radius);
                writer.WriteEndArray();
            }
            if (reinforcement.Hooks.Count > 0)
            {
                writer.WriteStartArray("hooks");
                foreach (var hook in reinforcement.Hooks)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("angleDegrees", hook.AngleDegrees);
                    writer.WriteNumber("innerRadius", hook.InnerRadius);
                    writer.WriteNumber("straightLength", hook.StraightLength);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            if (reinforcement.Distribution is { } distribution)
                WriteReinforcementDistribution(writer, distribution);
            if (reinforcement.MeshDefinition is { } mesh)
            {
                writer.WriteStartObject("meshDefinition");
                writer.WriteString("crossSize", mesh.CrossSize);
                writer.WriteString("longitudinalSize", mesh.LongitudinalSize);
                writer.WriteNumber("crossSpacing", mesh.CrossSpacing);
                writer.WriteNumber("longitudinalSpacing", mesh.LongitudinalSpacing);
                writer.WriteNumber("width", mesh.Width);
                writer.WriteNumber("length", mesh.Length);
                writer.WriteNumber("firstCrossBarStation", mesh.FirstCrossBarStation);
                writer.WriteNumber("firstLongitudinalBarStation", mesh.FirstLongitudinalBarStation);
                writer.WriteBoolean("crossBarsBelow", mesh.CrossBarsBelow);
                writer.WriteEndObject();
            }
            if (reinforcement.ExactSpacingOffsets.Count > 0)
            {
                writer.WriteStartArray("exactSpacingOffsets");
                foreach (ModelVector3D offset in reinforcement.ExactSpacingOffsets)
                    WriteVector(writer, null, offset);
                writer.WriteEndArray();
            }
            bool isStraightGroup = reinforcement.StraightGroup is not null;
            if (reinforcement.GroupPlacement is { } placement &&
                (isStraightGroup || reinforcement.ExactSpacingOffsets.Count == 0))
            {
                writer.WriteStartObject(isStraightGroup ? "straightGroup" : "groupPlacement");
                writer.WriteNumber("barCount", placement.BarCount);
                WriteVector(writer, "lastOffset", placement.LastOffset);
                if (placement.HasFirstOffset)
                {
                    WriteVector(writer, "firstOffset", placement.GetOffset(0));
                    if (placement.BarCount > 2)
                    {
                        var firstInterior = placement.GetOffset(1);
                        WriteVector(writer, "firstInteriorOffset", firstInterior);
                        if (placement.BarCount > 3)
                        {
                            var secondInterior = placement.GetOffset(2);
                            WriteVector(writer, "interiorStep", new(secondInterior.X - firstInterior.X,
                                secondInterior.Y - firstInterior.Y, secondInterior.Z - firstInterior.Z));
                        }
                    }
                }
                writer.WriteEndObject();
            }
            WriteAttributes(writer, reinforcement);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteGeneratedReinforcementGroups(Utf8JsonWriter writer,
        IReadOnlyList<ModelGeneratedReinforcementGroup> groups)
    {
        if (groups.Count == 0) return;
        writer.WriteStartArray("generatedReinforcementGroups");
        foreach (var group in groups)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", group.Id);
            writer.WriteString("guid", group.Guid);
            if (group.Source is { } source) writer.WriteNumber("sourceId", source.Id);
            if (group.Class is int @class) writer.WriteNumber("class", @class);
            if (group.StoredBounds is { } bounds)
            {
                writer.WriteStartObject("storedBounds");
                WriteVector(writer, "min", bounds.Min);
                WriteVector(writer, "max", bounds.Max);
                writer.WriteEndObject();
            }

            writer.WriteStartArray("members");
            foreach (var member in group.Members)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", member.Id);
                if (member.Guid is Guid guid) writer.WriteString("guid", guid);
                if (member.StoredPourObjectId is int pourId) writer.WriteNumber("storedPourObjectId", pourId);
                WriteReinforcementNumbering(writer, member.Numbering);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            WriteAttributes(writer, group);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteReinforcementNumbering(Utf8JsonWriter writer, ReinforcementNumberingRow? row)
    {
        if (row is not { } numbering)
        {
            writer.WriteNull("numbering");
            return;
        }

        writer.WriteStartObject("numbering");
        writer.WriteNumber("id", numbering.Id);
        writer.WriteNumber("field4", numbering.Field4);
        writer.WriteNumber("positionNumber", numbering.PositionNumber);
        writer.WriteNumber("startNumber", numbering.StartNumber);
        writer.WriteString("prefix", numbering.Prefix);
        writer.WriteEndObject();
    }

    private static void WriteReinforcementDistribution(Utf8JsonWriter writer, ReinforcementDistribution distribution)
    {
        writer.WriteStartObject("distribution");
        if (distribution.SpacingModeCode is int mode) writer.WriteNumber("spacingModeCode", mode);
        if (distribution.RequestedBarCount is int count) writer.WriteNumber("requestedBarCount", count);
        writer.WriteStartArray("spacingValues");
        foreach (double value in distribution.SpacingValues) writer.WriteNumberValue(value);
        writer.WriteEndArray();
        writer.WriteStartArray("placementPoints");
        foreach (ModelVector3D point in distribution.PlacementPoints) WriteVector(writer, null, point);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WritePlaneOperations(Utf8JsonWriter writer, IReadOnlyList<ModelPlaneOperation> operations)
    {
        if (operations.Count == 0) return;
        writer.WriteStartArray("planeOperations");
        foreach (var operation in operations)
        {
            writer.WriteStartObject();
            writer.WriteNumber("relationId", operation.Relation.Id);
            writer.WriteNumber("typeCode", operation.Relation.Type);
            writer.WriteNumber("targetId", operation.Target.Id);
            writer.WriteNumber("operandId", operation.Operand.Id);
            writer.WriteNumber("axesId", operation.Axes.Id);
            writer.WriteNumber("coordinateLength", operation.CoordinateSystem.Length);
            WriteVector(writer, "origin", operation.Origin);
            WriteVector(writer, "firstDirection", operation.Axes.FirstDirection);
            WriteVector(writer, "secondDirection", operation.Axes.SecondDirection);
            WriteVector(writer, "normal", operation.Normal);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteFiniteNumber(Utf8JsonWriter writer, string propertyName, double value, long offset = 0)
    {
        if (!double.IsFinite(value))
            throw FormatError.At(string.Create(CultureInfo.InvariantCulture, $"Non-finite number {value} in '{propertyName}'"), offset);
        writer.WriteNumber(propertyName, value);
    }

    private static void WritePoint(Utf8JsonWriter writer, string propertyName, ModelPoint pt)
    {
        writer.WriteStartObject(propertyName);
        writer.WriteNumber("id", pt.Id);
        long ptOff = pt.Offset;
        WriteFiniteNumber(writer, "x", pt.X, ptOff > 0 ? ptOff + 8 : 0);
        WriteFiniteNumber(writer, "y", pt.Y, ptOff > 0 ? ptOff + 16 : 0);
        WriteFiniteNumber(writer, "z", pt.Z, ptOff > 0 ? ptOff + 24 : 0);
        writer.WriteEndObject();
    }

    private static void WriteRectangularSection(Utf8JsonWriter writer, string name, ModelRectangularSection section)
    {
        writer.WriteStartObject(name);
        writer.WriteNumber("height", section.Height);
        writer.WriteNumber("width", section.Width);
        writer.WriteEndObject();
    }

    private static void WriteIds(Utf8JsonWriter writer, string name, IReadOnlyList<int> ids)
    {
        writer.WriteStartArray(name);
        foreach (int id in ids) writer.WriteNumberValue(id);
        writer.WriteEndArray();
    }

    private static void WriteVector(Utf8JsonWriter writer, string? propertyName, ModelVector3D vector)
    {
        if (propertyName is null) writer.WriteStartObject();
        else writer.WriteStartObject(propertyName);
        writer.WriteNumber("x", vector.X);
        writer.WriteNumber("y", vector.Y);
        writer.WriteNumber("z", vector.Z);
        writer.WriteEndObject();
    }

    private static void WriteBentPlateGeometry(Utf8JsonWriter writer, ModelBentPlateGeometry plate)
    {
        writer.WriteStartObject("bentPlateGeometry");
        writer.WriteNumber("width", plate.Width);
        writer.WriteNumber("thickness", plate.Thickness);
        WriteVector(writer, "widthAxis", plate.WidthAxis);
        writer.WriteStartArray("negativeSide");
        foreach (var point in plate.NegativeSide) WriteVector(writer, null, point);
        writer.WriteEndArray();
        writer.WriteStartArray("positiveSide");
        foreach (var point in plate.PositiveSide) WriteVector(writer, null, point);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WritePlateGeometry(Utf8JsonWriter writer, ModelPlateGeometry plate)
    {
        writer.WriteStartObject("centeredPlateGeometry");
        writer.WriteNumber("thickness", plate.Thickness);
        WriteVector(writer, "normal", plate.Normal);
        writer.WriteStartArray("negativeFace");
        foreach (ModelVector3D point in plate.NegativeFace)
            WriteVector(writer, null, point);
        writer.WriteEndArray();
        writer.WriteStartArray("positiveFace");
        foreach (ModelVector3D point in plate.PositiveFace)
            WriteVector(writer, null, point);
        writer.WriteEndArray();
        if (plate.ChamferCrossing is { } crossing)
        {
            writer.WriteStartObject("chamferCrossing");
            writer.WriteNumber("otherEdgeStartVertexIndex", crossing.OtherEdgeStartVertexIndex);
            writer.WriteNumber("chamferFraction", crossing.ChamferFraction);
            writer.WriteEndObject();
        }
        if (plate.Arcs.Count > 0)
        {
            writer.WriteStartArray("arcs");
            foreach (ModelPlateArc arc in plate.Arcs)
            {
                writer.WriteStartObject();
                writer.WriteNumber("startVertexIndex", arc.StartVertexIndex);
                WriteVector(writer, "center", arc.Center);
                writer.WriteNumber("radius", arc.Radius);
                writer.WriteNumber("sweepRadians", arc.SweepRadians);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
    }

    private static void WriteFlaredFootingGeometry(Utf8JsonWriter writer, ModelFlaredFootingGeometry footing)
    {
        writer.WriteStartObject("flaredFootingGeometry");
        WriteVector(writer, "axis", footing.Axis);
        writer.WriteStartArray("startContour");
        foreach (var point in footing.StartContour) WriteVector(writer, null, point);
        writer.WriteEndArray();
        writer.WriteStartArray("endContour");
        foreach (var point in footing.EndContour) WriteVector(writer, null, point);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WritePolybeamPath(Utf8JsonWriter writer, ModelPolybeamPath path)
    {
        writer.WriteStartObject("polybeamPath");
        writer.WriteStartArray("vertices");
        foreach (ModelVector3D point in path.Vertices)
            WriteVector(writer, null, point);
        writer.WriteEndArray();
        writer.WriteStartObject("arc");
        writer.WriteNumber("startVertexIndex", path.Arc.StartVertexIndex);
        WriteVector(writer, "center", path.Arc.Center);
        WriteVector(writer, "normal", path.Arc.Normal);
        writer.WriteNumber("radius", path.Arc.Radius);
        writer.WriteNumber("sweepRadians", path.Arc.SweepRadians);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WritePartGeometry(Utf8JsonWriter writer, ModelPartGeometry geometry)
    {
        writer.WriteStartObject("storedGeometry");
        writer.WriteNumber("rootId", geometry.Root.Id);
        writer.WriteNumber("kindCode", geometry.Root.KindCode);
        if (geometry.Root.PointListId is int id)
            writer.WriteNumber("pointListId", id);
        else
            writer.WriteNumber("field16", geometry.Root.Field16);

        if (geometry.Points is { } points)
        {
            writer.WriteStartArray("points");
            foreach (GeometryListPoint point in points)
            {
                writer.WriteStartObject();
                WriteVector(writer, "position", point.Position);
                writer.WriteNumber("code", point.Code);
                writer.WriteStartObject("parameters");
                writer.WriteNumber("field256", point.Parameters.Field256);
                writer.WriteNumber("field296", point.Parameters.Field296);
                writer.WriteNumber("field376", point.Parameters.Field376);
                writer.WriteNumber("field416", point.Parameters.Field416);
                writer.WriteEndObject();
                if (point.CornerRadius is float radius)
                    writer.WriteNumber("cornerRadius", radius);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
    }

    private static void WriteAttributes(Utf8JsonWriter writer, ModelObject obj)
    {
        if (obj.StringAttributes.Count > 0)
        {
            writer.WriteStartObject("stringAttributes");
            foreach (var (k, v) in obj.StringAttributes)
                writer.WriteString(k, v);
            writer.WriteEndObject();
        }

        if (obj.NumericAttributes.Count > 0)
        {
            writer.WriteStartObject("numericAttributes");
            foreach (var (k, v) in obj.NumericAttributes)
            {
                long offset = obj.NumericAttributeOffsets != null && obj.NumericAttributeOffsets.TryGetValue(k, out long off) ? off : 0;
                WriteFiniteNumber(writer, k, v, offset);
            }
            writer.WriteEndObject();
        }
    }
}
