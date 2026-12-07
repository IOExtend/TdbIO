namespace TdbIO;

/// <summary>The kind of a file, found from its content and, for some formats, its file name.</summary>
public enum TdbFileKind
{
    /// <summary>Not a recognised file.</summary>
    Unknown,

    /// <summary>A model database: gzip data that unpacks to <c>Xsteel</c> with type byte 0x85 (<c>.db1</c> files and their
    /// <c>.bak</c> copies).</summary>
    Db1,

    /// <summary>A model records file: gzip data that unpacks to <c>Xsteel</c> with type byte 0x80 (<c>.db2</c> files and their
    /// <c>.bak</c> copies).</summary>
    Db2,

    /// <summary>A drawing file (<c>.dg</c>): gzip data that unpacks to <c>Xsteel</c> with type byte 0x20.</summary>
    Drawing,

    /// <summary>An id range file: gzip data that unpacks to <c>IdRangeMapper</c> (<c>.idrm</c> files).</summary>
    IdRanges,

    /// <summary>A GUID map file: gzip data that unpacks to <c>!Guid mapping for </c> (<c>guid.mapper</c>).</summary>
    GuidMapper,

    /// <summary>A DBV@ file: gzip data that unpacks to <c>DBV@</c>. Uncompressed <c>DBV@</c> data is <see cref="Unknown"/>.</summary>
    Dbv,

    /// <summary>A history file: an uncompressed SQLite 3 database (<c>history.db</c>).</summary>
    History,

    /// <summary>A DSTV NC file (<c>.nc1</c>): uncompressed text that starts with the line <c>ST</c>.</summary>
    Nc1,

    /// <summary>A template (<c>.tpl</c>, <c>.rpt</c>): uncompressed text whose first word is <c>template</c>, after an
    /// optional UTF-8 byte order mark and blank lines.</summary>
    Template,

    /// <summary>A report (<c>.xsr</c>). Reports have no signature: a file is a report only when its content is not
    /// recognised and its name ends with <c>.xsr</c>.</summary>
    Report,

    /// <summary>An uncompressed drawing layout file (<c>.lay</c>) of version 7.98 or 9.52.</summary>
    DrawingLayout,

    /// <summary>An uncompressed drawing snapshot (<c>.dg.dpm</c>) with a <c>DPM</c> header.</summary>
    DrawingSnapshot,

    /// <summary>A gzip-compressed version 10 profile catalog (<c>profdb.bin</c>).</summary>
    ProfileCatalog,

    /// <summary>A shape definition XML file from the shape catalog.</summary>
    ShapeDefinition,

    /// <summary>A shape geometry XML file, optionally gzip-compressed as a <c>.tez</c> file.</summary>
    ShapeGeometry,

    /// <summary>An uncompressed TrimBIM cache file with the <c>TRB8</c> identifier.</summary>
    TrimBim,

    /// <summary>An uncompressed Tekla object group definition with a <c>TITLE_OBJECT_GROUP</c> header.</summary>
    ObjectGroup,

    /// <summary>An uncompressed Tekla object representation definition with a <c>REPRESENTATIONS</c> header.</summary>
    ObjectRepresentation,

    /// <summary>A saved rectangular grid property file (<c>.grd</c>).</summary>
    RectangularGridPreset,

    /// <summary>A saved radial grid property file (<c>.rgrd</c>).</summary>
    RadialGridPreset,

    /// <summary>A saved property file for an individual model grid line (<c>.grdp</c>).</summary>
    GridLinePreset,

    /// <summary>A gzip-compressed layer table named <c>layers.tsfodat</c>.</summary>
    LegacyReferenceLayers,

    /// <summary>A gzip-compressed material table named <c>materials.tsfodat</c>.</summary>
    LegacyReferenceMaterials,

    /// <summary>A gzip-compressed geometry instance table named <c>instances.tsfodat</c>.</summary>
    LegacyReferenceInstances,

    /// <summary>A gzip-compressed geometry definition table named <c>definitions.tsfodat</c>.</summary>
    LegacyReferenceDefinitions,

    /// <summary>A gzip-compressed image table named <c>textures.tsfodat</c>.</summary>
    LegacyReferenceTextures,

    /// <summary>A gzip-compressed reference object table named <c>foreignobjects.tsfodat</c>.</summary>
    LegacyReferenceObjects,

    /// <summary>A gzip-compressed reference object relationship table named <c>hierarchy.tsfodat</c>.</summary>
    LegacyReferenceHierarchy,

    /// <summary>A gzip-compressed reference object attribute table named <c>attributes.tsfodat</c>.</summary>
    LegacyReferenceAttributes,

    /// <summary>A gzip-compressed drawable link table named <c>objects.tsfodat</c>.</summary>
    LegacyReferenceDrawables,

    /// <summary>A gzip-compressed placed geometry table named <c>zkit.tsfodat</c>.</summary>
    LegacyReferenceZKit,

    /// <summary>A gzip-compressed reference import diagnostics table named <c>info.tsfodat</c>.</summary>
    LegacyReferenceInfo,

    /// <summary>A gzip-compressed reference polygonal solid table named <c>solids.tsfodat</c>.</summary>
    LegacyReferenceSolids,

    /// <summary>A gzip-compressed drawing database (<c>.dg</c>) with Xsteel type byte 0x23.</summary>
    DrawingDatabase,

    /// <summary>A model view property preset (<c>.mvi</c>), recognised by its name and property header.</summary>
    ModelViewPreset,

    /// <summary>A gzip-compressed version 3 material catalog (<c>matdb.bin</c>).</summary>
    MaterialCatalog,

    /// <summary>A version 3 bolt element catalog (<c>screwdb.db</c>).</summary>
    BoltCatalog,

    /// <summary>A version 3 bolt assembly catalog (<c>assdb.db</c>).</summary>
    BoltAssemblyCatalog,
}
