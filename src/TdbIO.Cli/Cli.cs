using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using IOScene;
using IOViewer.Exporters;
using IOViewer.Model;
using TdbIO.Scene;

namespace TdbIO.CommandLine;

/// <summary>The command line of the <c>tdbio</c> tool: usage text, argument parsing, the commands and the exit codes. It
/// uses only the public API of the library.</summary>
internal static class Cli
{
    public const int ExitOk = 0;
    public const int ExitUsage = 1;
    public const int ExitInput = 2;

    internal const string UsageText = """
        Usage: tdbio info <file> [--json] [--encoding ascii|utf-8|cp1251|cp1252|cp932]
               tdbio tables <file> [--json]
               tdbio text <file> [--json] [--pool-save-stamps]
               tdbio history <file> [--json]
               tdbio export <file> [output] [--indent] [--project-metadata] [--scene-json] [--ifc] [--html]
                      [--encoding ascii|utf-8|cp1251|cp1252|cp932] [--profile-catalog <file>]
                      [--material-catalog <file>] [--shape-catalog <path>]
                      [--round-bar-alias <prefix>] [--rebar-catalog <file>]
                      [--rebar-model-options <file>] [--reference-models] [--reference-visibility <file>]
                      [--transparent-parts] [--model-views | --model-view <id>] [--grid-axes]
                      [--task-schedule] [--task-scenario <id>]
               tdbio --help | -h | --version

        Commands:
          info      The kind of the file and its main values.
          tables    The table sections of a model database (.db1), DBV@ file, or Xsteel type 0x23 drawing (.dg).
          text      The text chains of a model database (.db1), one line each. Save stamps show only their date.
          history   Revisions and object actions in a main history.db file.
          export    Writes a model database (.db1) as JSON, IFC, or a 3D HTML viewer.
                    TrimBIM caches (.trb) export as scene JSON or a 3D HTML viewer.
                    Drawing snapshots (.dg.dpm), catalogs (profdb.bin, matdb.bin, screwdb.db, assdb.db) and shape files (.xml, .tez)
                    export as native JSON.

        Arguments:
          <file>    Path to input file (.db1, .db2, DBV@, etc.).
          [output]  Destination path for exported file (.json, .ifc, or .html).
                    If omitted, JSON is written to stdout.

        Options:
          --json        Write one JSON object instead of text (info, tables, text, history).
          --pool-save-stamps  List save times from the model's string pool instead of text sections (text only).
          --indent      Format the JSON output with indentation (export only).
          --project-metadata  Include saved project information, phases, base points, reference models and planning data in native model JSON.
          --scene-json  Export as IOScene neutral scene JSON instead of Tekla object model JSON.
          --ifc         Force export format to IFC STEP physical file.
          --html        Force export format to standalone interactive 3D WebGL HTML viewer.
          --transparent-parts          Display model parts at 50% opacity in DB1 scene JSON or HTML.
          --model-views                Include named saved model views in DB1 scene JSON or HTML.
          --model-view <id>            Include one saved model view and apply its object representation.
          --grid-axes                  Include saved straight grid axes in DB1 scene JSON or HTML.
          --reference-models            Include saved reference caches in DB1 scene JSON or HTML.
          --task-schedule               Include saved planning tasks in DB1 scene JSON or HTML.
          --task-scenario <id>          Export the tasks of one saved scenario by its DB1 identifier.
          --reference-visibility <file> Include only the reference models visible in the chosen xs_user.* file.
          --profile-catalog <file>  Use catalog sections and proxy dimensions in scene JSON or HTML.
          --material-catalog <file> Use the given material catalog for model view and appearance filters.
          --shape-catalog <path>  Read a model folder or .tsc archive for scene JSON or HTML. Repeat in priority order.
          --round-bar-alias <prefix>  Use an exact additional solid round bar prefix in DB1 JSON or HTML exports.
          --rebar-catalog <file>          Use rebar_database.inp to draw supported bars in scene JSON or HTML.
          --rebar-model-options <file>    Use the model's options_model.db for supported plane-cut bars.
          --encoding    The text encoding for templates, reports, model databases (.db1), DBV@ files and
                        drawing snapshots (.dg.dpm) and catalogs (profdb.bin, matdb.bin, screwdb.db, assdb.db), instead of detecting it (info, export).

        Use -- before a file name that starts with a hyphen. Everything after -- is a file name.

        Warnings go to stderr and do not change the exit code.
        Exit codes: 0 done, 1 usage error, 2 input error (missing, malformed or unsupported file).
        """;

    private static readonly string[] TableColumns = ["ordinal", "offset", "key", "rowSize", "descriptors", "rows", "end"];
    private static readonly string[] TextColumns = ["section", "headId", "rows", "length", "stamp", "savedAt", "text"];
    private static readonly string[] OrphanColumns = ["section", "id"];
    private static readonly string[] PoolSaveStampColumns = ["headId", "offset", "savedAt"];

    private sealed record Command(
        string Name,
        string Path,
        string? OutputPath,
        bool Json,
        bool Indent,
        bool ProjectMetadata,
        bool SceneJson,
        bool Ifc,
        bool Html,
        Encoding? Encoding,
        string? ProfileCatalogPath,
        string? MaterialCatalogPath,
        string[] ShapeCatalogPaths,
        string[] RoundBarAliases,
        string? ReinforcementCatalogPath,
        string? ReinforcementModelOptionsPath,
        bool PoolSaveStamps,
        bool TransparentParts,
        bool IncludeModelViews,
        int? ModelViewId,
        bool IncludeGridAxes,
        bool IncludeReferenceModels,
        string? ReferenceVisibilityPath,
        bool IncludeTaskSchedule,
        int? TaskScenarioId);

    // A usage error found while parsing or after the kind is known.
    private sealed class UsageException(string message) : Exception(message);

    // The file is fine but of a kind the command does not handle.
    private sealed class WrongKindException(string message) : Exception(message);

    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        switch (args)
        {
            case ["--help" or "-h"]:
                stdout.WriteLine(UsageText);
                return ExitOk;
            case ["--version"]:
                string version = typeof(Cli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
                stdout.WriteLine($"tdbio {version.Split('+')[0]}");
                return ExitOk;
        }

        try
        {
            Command command = Parse(args);
            if (command.Name == "history")
            {
                WriteHistory(stdout, HistoryDocument.ReadChanges(command.Path), command.Json);
                return ExitOk;
            }

            if (command.Encoding != null)
            {
                TdbFileKind kind = TdbFile.DetectKind(command.Path);
                if (kind is not (TdbFileKind.Template or TdbFileKind.Report or TdbFileKind.Db1 or TdbFileKind.Dbv
                    or TdbFileKind.DrawingSnapshot or TdbFileKind.ProfileCatalog or TdbFileKind.MaterialCatalog
                    or TdbFileKind.BoltCatalog or TdbFileKind.BoltAssemblyCatalog
                    or TdbFileKind.ObjectGroup or TdbFileKind.ObjectRepresentation))
                    throw new UsageException("Option '--encoding' applies to templates, reports, model databases (.db1), DBV@ files, drawing snapshots, catalogs and object group or representation files only.");
            }

            TdbDocument doc = TdbFile.Open(command.Path, new TdbReadOptions
            {
                TextEncoding = command.Encoding,
                RoundBarProfileAliases = command.RoundBarAliases.ToHashSet(StringComparer.Ordinal),
            });
            if (command.RoundBarAliases.Length != 0 && doc is not Db1Document)
                throw new UsageException("Option '--round-bar-alias' applies to model databases (.db1).");

            // Scene exporters read and check the scene before writing to stdout. Other commands keep their buffered output.
            using var buffer = command is { Name: "export", SceneJson: true, OutputPath: null }
                ? null : new StringWriter();
            TextWriter output = (TextWriter?)buffer ?? stdout;
            string? error = null;
            var commandWarnings = new List<string>();
            switch (command.Name)
            {
                case "info": error = Info(output, doc, command.Json, commandWarnings); break;
                case "tables": Tables(output, doc, command.Json); break;
                case "export": commandWarnings.AddRange(Export(output, doc, command)); break;
                default: Text(output, doc, command.Json, command.PoolSaveStamps); break;
            }
            if (buffer != null) stdout.Write(buffer.ToString());
            foreach (string warning in doc.Warnings) stderr.WriteLine($"tdbio: warning: {warning}");
            foreach (string warning in commandWarnings) stderr.WriteLine($"tdbio: warning: {warning}");
            if (error != null)
            {
                stderr.WriteLine($"tdbio: {error}");
                return ExitInput;
            }
            return ExitOk;
        }
        catch (UsageException e)
        {
            stderr.WriteLine($"tdbio: {e.Message}");
            stderr.WriteLine("Run 'tdbio --help' for usage.");
            return ExitUsage;
        }
        catch (Exception e) when (e is WrongKindException or InvalidDataException or NotSupportedException or IOException
                                      or UnauthorizedAccessException)
        {
            stderr.WriteLine($"tdbio: {e.Message}");
            return ExitInput;
        }
    }

    private static Command Parse(string[] args)
    {
        if (args.Length == 0) throw new UsageException("No command given.");
        string name = args[0];
        if (name is not ("info" or "tables" or "text" or "history" or "export")) throw new UsageException($"Unknown command '{name}'.");

        string? path = null;
        string? outputPath = null;
        string? encodingName = null;
        string? profileCatalogPath = null;
        string? materialCatalogPath = null;
        var shapeCatalogPaths = new List<string>();
        var roundBarAliases = new List<string>();
        string? reinforcementCatalogPath = null;
        string? reinforcementModelOptionsPath = null;
        string? referenceVisibilityPath = null;
        bool json = false;
        bool indent = false;
        bool projectMetadata = false;
        bool sceneJson = false;
        bool ifc = false;
        bool html = false;
        bool poolSaveStamps = false;
        bool referenceModels = false;
        bool transparentParts = false;
        bool modelViews = false;
        int? modelViewId = null;
        bool gridAxes = false;
        bool taskSchedule = false;
        int? taskScenarioId = null;

        bool optionsEnded = false;
        for (int i = 1; i < args.Length; i++)
        {
            string arg = args[i];
            if (optionsEnded)
            {
                AddPath(arg);
                continue;
            }

            if (arg == "--")
            {
                optionsEnded = true;
            }
            else if (arg == "--json")
            {
                if (json) throw new UsageException("Option '--json' is repeated.");
                json = true;
            }
            else if (arg == "--pool-save-stamps" && name == "text")
            {
                if (poolSaveStamps) throw new UsageException("Option '--pool-save-stamps' is repeated.");
                poolSaveStamps = true;
            }
            else if (arg == "--indent" && name == "export")
            {
                if (indent) throw new UsageException("Option '--indent' is repeated.");
                indent = true;
            }
            else if (arg == "--project-metadata" && name == "export")
            {
                if (projectMetadata) throw new UsageException("Option '--project-metadata' is repeated.");
                projectMetadata = true;
            }
            else if (arg == "--scene-json" && name == "export")
            {
                if (sceneJson) throw new UsageException("Option '--scene-json' is repeated.");
                sceneJson = true;
            }
            else if (arg == "--ifc" && name == "export")
            {
                if (ifc) throw new UsageException("Option '--ifc' is repeated.");
                ifc = true;
            }
            else if (arg == "--html" && name == "export")
            {
                if (html) throw new UsageException("Option '--html' is repeated.");
                html = true;
            }
            else if (arg == "--transparent-parts" && name == "export")
            {
                if (transparentParts) throw new UsageException("Option '--transparent-parts' is repeated.");
                transparentParts = true;
            }
            else if (arg == "--model-views" && name == "export")
            {
                if (modelViews) throw new UsageException("Option '--model-views' is repeated.");
                modelViews = true;
            }
            else if (arg == "--model-view" && name == "export")
            {
                if (modelViewId.HasValue) throw new UsageException("Option '--model-view' is repeated.");
                if (i + 1 == args.Length ||
                    !int.TryParse(args[++i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int viewId))
                    throw new UsageException("Option '--model-view' needs a saved DB1 view identifier.");
                modelViewId = viewId;
            }
            else if (arg == "--grid-axes" && name == "export")
            {
                if (gridAxes) throw new UsageException("Option '--grid-axes' is repeated.");
                gridAxes = true;
            }
            else if (arg == "--reference-models" && name == "export")
            {
                if (referenceModels) throw new UsageException("Option '--reference-models' is repeated.");
                referenceModels = true;
            }
            else if (arg == "--task-schedule" && name == "export")
            {
                if (taskSchedule) throw new UsageException("Option '--task-schedule' is repeated.");
                taskSchedule = true;
            }
            else if (arg == "--task-scenario" && name == "export")
            {
                if (taskScenarioId.HasValue) throw new UsageException("Option '--task-scenario' is repeated.");
                if (i + 1 == args.Length ||
                    !int.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out int scenarioId))
                    throw new UsageException("Option '--task-scenario' needs a DB1 scenario identifier or 0 for tasks without a resolved scenario.");
                taskScenarioId = scenarioId;
            }
            else if (arg == "--reference-visibility" && name == "export")
            {
                if (referenceVisibilityPath != null) throw new UsageException("Option '--reference-visibility' is repeated.");
                if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException("Option '--reference-visibility' needs an xs_user.* file path.");
                referenceVisibilityPath = args[++i];
            }
            else if (arg == "--profile-catalog" && name == "export")
            {
                if (profileCatalogPath != null) throw new UsageException("Option '--profile-catalog' is repeated.");
                if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1] == "--")
                    throw new UsageException("Option '--profile-catalog' needs a file path.");
                profileCatalogPath = args[++i];
            }
            else if (arg == "--material-catalog" && name == "export")
            {
                if (materialCatalogPath != null) throw new UsageException("Option '--material-catalog' is repeated.");
                if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException("Option '--material-catalog' needs a file path.");
                materialCatalogPath = args[++i];
            }
            else if (arg == "--shape-catalog" && name == "export")
            {
                if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException("Option '--shape-catalog' needs a folder or .tsc archive.");
                shapeCatalogPaths.Add(args[++i]);
            }
            else if (arg == "--rebar-catalog" && name == "export")
            {
                if (reinforcementCatalogPath != null) throw new UsageException("Option '--rebar-catalog' is repeated.");
                if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException("Option '--rebar-catalog' needs a file path.");
                reinforcementCatalogPath = args[++i];
            }
            else if (arg == "--round-bar-alias" && name == "export")
            {
                if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException("Option '--round-bar-alias' needs a profile prefix.");
                roundBarAliases.Add(args[++i]);
            }
            else if (arg == "--rebar-model-options" && name == "export")
            {
                if (reinforcementModelOptionsPath != null) throw new UsageException("Option '--rebar-model-options' is repeated.");
                if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException("Option '--rebar-model-options' needs a file path.");
                reinforcementModelOptionsPath = args[++i];
            }
            else if (arg == "--encoding" && name is ("info" or "export"))
            {
                if (encodingName != null) throw new UsageException("Option '--encoding' is repeated.");
                if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException("Option '--encoding' needs a value.");
                encodingName = args[++i];
            }
            else
            {
                if (arg.StartsWith('-')) throw new UsageException($"Unknown option '{arg}' for '{name}'.");
                AddPath(arg);
            }
        }
        if (path == null) throw new UsageException("No file given.");

        if (name == "export")
        {
            if (outputPath != null && AreSameFile(path, outputPath))
            {
                throw new UsageException("The output file path must not be the same as the input file.");
            }

            int formatFlags = (sceneJson ? 1 : 0) + (ifc ? 1 : 0) + (html ? 1 : 0);
            if (formatFlags > 1)
            {
                throw new UsageException("Options '--scene-json', '--ifc', and '--html' are mutually exclusive.");
            }

            if (formatFlags == 0 && outputPath != null)
            {
                string ext = Path.GetExtension(outputPath);
                if (ext.Equals(".ifc", StringComparison.OrdinalIgnoreCase))
                {
                    ifc = true;
                }
                else if (ext.Equals(".html", StringComparison.OrdinalIgnoreCase) || ext.Equals(".htm", StringComparison.OrdinalIgnoreCase))
                {
                    html = true;
                }
                else if (outputPath.EndsWith(".scene.json", StringComparison.OrdinalIgnoreCase))
                {
                    sceneJson = true;
                }
            }
        }

        if (projectMetadata && (sceneJson || ifc || html))
            throw new UsageException("Option '--project-metadata' applies to native model JSON.");
        if (profileCatalogPath != null && !sceneJson && !html)
            throw new UsageException("Option '--profile-catalog' applies to scene JSON and HTML exports.");
        if (profileCatalogPath != null && outputPath != null && AreSameFile(profileCatalogPath, outputPath))
            throw new UsageException("The output file path must not be the same as the profile catalog.");
        if (materialCatalogPath != null && !sceneJson && !html)
            throw new UsageException("Option '--material-catalog' applies to scene JSON and HTML exports.");
        if (materialCatalogPath != null && outputPath != null && AreSameFile(materialCatalogPath, outputPath))
            throw new UsageException("The output file path must not be the same as the material catalog.");
        if (shapeCatalogPaths.Count > 0 && !sceneJson && !html)
            throw new UsageException("Option '--shape-catalog' applies to scene JSON and HTML exports.");
        if (roundBarAliases.Count > 0 && ifc)
            throw new UsageException("Option '--round-bar-alias' applies to DB1 JSON and HTML exports.");

        if (reinforcementCatalogPath != null && !sceneJson && !html)
            throw new UsageException("Option '--rebar-catalog' applies to scene JSON and HTML exports.");
        if (reinforcementCatalogPath != null && outputPath != null && AreSameFile(reinforcementCatalogPath, outputPath))
            throw new UsageException("The output file path must not be the same as the reinforcement catalog.");
        if (reinforcementModelOptionsPath != null && (!sceneJson && !html || reinforcementCatalogPath == null))
            throw new UsageException("Option '--rebar-model-options' applies to scene JSON and HTML exports with '--rebar-catalog'.");
        if (reinforcementModelOptionsPath != null && outputPath != null && AreSameFile(reinforcementModelOptionsPath, outputPath))
            throw new UsageException("The output file path must not be the same as the reinforcement model options.");
        if (transparentParts && !sceneJson && !html)
            throw new UsageException("Option '--transparent-parts' applies to DB1 scene JSON and HTML exports.");
        if (modelViews && !sceneJson && !html)
            throw new UsageException("Option '--model-views' applies to DB1 scene JSON and HTML exports.");
        if (modelViewId.HasValue && !sceneJson && !html)
            throw new UsageException("Option '--model-view' applies to DB1 scene JSON and HTML exports.");
        if (modelViewId.HasValue && modelViews)
            throw new UsageException("Options '--model-view' and '--model-views' are mutually exclusive.");
        if (gridAxes && !sceneJson && !html)
            throw new UsageException("Option '--grid-axes' applies to DB1 scene JSON and HTML exports.");
        bool includeReferenceModels = referenceModels || referenceVisibilityPath != null;
        if (includeReferenceModels && !sceneJson && !html)
            throw new UsageException("Reference model options apply to DB1 scene JSON and HTML exports.");
        if (referenceVisibilityPath != null && outputPath != null && AreSameFile(referenceVisibilityPath, outputPath))
            throw new UsageException("The output file path must not be the same as the reference visibility file.");
        bool includeTaskSchedule = taskSchedule || taskScenarioId.HasValue;
        if (includeTaskSchedule && !sceneJson && !html)
            throw new UsageException("Task schedule options apply to DB1 scene JSON and HTML exports.");

        return new Command(name, path, outputPath, json, indent, projectMetadata, sceneJson, ifc, html,
            encodingName == null ? null : EncodingOf(encodingName), profileCatalogPath, materialCatalogPath, shapeCatalogPaths.ToArray(),
            roundBarAliases.ToArray(), reinforcementCatalogPath, reinforcementModelOptionsPath, poolSaveStamps, transparentParts,
            modelViews || modelViewId.HasValue, modelViewId, gridAxes, includeReferenceModels, referenceVisibilityPath,
            includeTaskSchedule, taskScenarioId);

        void AddPath(string arg)
        {
            if (string.IsNullOrWhiteSpace(arg)) throw new UsageException("The file name is empty.");
            if (path == null) path = arg;
            else if (outputPath == null && name == "export") outputPath = arg;
            else throw new UsageException($"Unexpected argument '{arg}'.");
        }
    }

    // Strict encodings: a byte the encoding does not define is an input error, never replaced.
    private static Encoding EncodingOf(string name) => name switch
    {
        "ascii" => Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
        // With the identifier the encoding has a preamble, so the library drops a byte order mark at the start.
        "utf-8" => new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true),
        "cp1251" => WindowsCodePage(1251),
        "cp1252" => WindowsCodePage(1252),
        "cp932" => WindowsCodePage(932),
        _ => throw new UsageException($"Unknown encoding '{name}'."),
    };

    private static Encoding WindowsCodePage(int page) =>
        CodePagesEncodingProvider.Instance.GetEncoding(page, EncoderFallback.ExceptionFallback,
            DecoderFallback.ExceptionFallback)!;

    private static string? Info(TextWriter w, TdbDocument doc, bool json, List<string> infoWarnings)
    {
        var fields = new List<KeyValuePair<string, object?>>();
        TrimBimImportAttribute[] importMetadata = [];
        void Add(string key, object? value) => fields.Add(new(key, value));

        string? error = null;
        Add("kind", doc.Kind.ToString());
        switch (doc)
        {
            case Db1Document db1:
                Add("version", db1.Version);
                Add("modelGuid", db1.ModelGuid);
                Add("idMapEntries", db1.IdMap?.Count);
                Add("idMapField65", db1.IdMapField65 is uint field65 ? new Hex(field65) : null);
                Add("idMapField73", db1.IdMapField73);
                try
                {
                    Add("drawings", db1.ReadDrawings().Count);
                }
                catch (InvalidDataException e)
                {
                    // info did not read the tables before it counted drawings, so a failure to count them stays a warning.
                    infoWarnings.Add($"drawings are not counted: {e.Message}");
                }
                try
                {
                    var sections = db1.ReadTextSections();
                    var chains = sections.SelectMany(s => s.Chains).ToList();
                    Add("textSections", sections.Count);
                    Add("textChains", chains.Count);
                    Add("saveStamps", chains.Count(c => c.IsSaveStamp));
                    Add("lastSavedAt", chains.Max(c => c.SavedAt));
                }
                catch (InvalidDataException e)
                {
                    error = e.Message;
                }
                break;
            case Db2Document db2:
                Add("version", db2.Version);
                Add("modelGuid", db2.ModelGuid);
                Add("records", db2.Records.Count);
                Add("rows", db2.Records.Sum(r => (long)r.Count));
                break;
            case DrawingDocument drawing:
                Add("version", drawing.Version);
                Add("headerEntries", drawing.HeaderEntryCount);
                Add("contentOffset", drawing.ContentOffset);
                Add("contentLength", drawing.Content.Length);
                break;
            case DrawingDatabaseDocument drawing:
                Add("version", drawing.Version);
                Add("contentOffset", drawing.ContentOffset);
                Add("contentLength", drawing.Payload.Length - drawing.ContentOffset);
                Add("sections", drawing.Sections.Count);
                Add("rows", drawing.Sections.Sum(section => (long)section.Count));
                break;
            case DrawingLayoutDocument layout:
                Add("version", layout.Version);
                Add("headerEntries", layout.HeaderEntryCount);
                Add("contentOffset", layout.ContentOffset);
                Add("contentLength", layout.Content.Length);
                break;
            case DrawingSnapshotDocument snapshot:
                Add("title", snapshot.Title);
                Add("width", snapshot.Size.Width);
                Add("height", snapshot.Size.Height);
                Add("firstViewId", snapshot.FirstViewId);
                Add("contentOffset", snapshot.ContentOffset);
                Add("contentLength", snapshot.Content.Length);
                break;
            case ProfileCatalogDocument profiles:
                Add("version", profiles.Version);
                Add("sections", profiles.Sections.Count);
                Add("profiles", profiles.Profiles.Count);
                Add("properties", profiles.Properties.Count);
                Add("definitions", profiles.Definitions.Count);
                Add("textProperties", profiles.TextProperties.Count);
                Add("propertyDefinitions", profiles.PropertyDefinitions.Count);
                break;
            case MaterialCatalogDocument materials:
                Add("version", materials.Version);
                Add("sections", materials.Sections.Count);
                Add("grades", materials.Grades.Count);
                Add("properties", materials.Properties.Count);
                Add("propertyDefinitions", materials.PropertyDefinitions.Count);
                Add("labels", materials.Labels.Count);
                break;
            case BoltCatalogDocument bolts:
                Add("version", bolts.Version);
                Add("elements", bolts.Elements.Count);
                break;
            case BoltAssemblyCatalogDocument assemblies:
                Add("version", assemblies.Version);
                Add("assemblies", assemblies.Assemblies.Count);
                break;
            case ShapeDefinitionDocument shape:
                if (shape.Version.Length > 0) Add("version", shape.Version);
                Add("name", shape.Name);
                Add("shapeId", shape.ShapeId.ToString("D"));
                Add("geometryId", shape.GeometryId.ToString("D"));
                if (shape.IsSolid is bool solid) Add("isSolid", solid);
                break;
            case ShapeGeometryDocument geometry:
                Add("geometryId", geometry.GeometryId?.ToString("D"));
                Add("points", geometry.Points.Count);
                Add("faces", geometry.Faces.Count);
                Add("edges", geometry.Edges.Count);
                break;
            case GuidMapperDocument mapper:
                Add("pairs", mapper.Pairs.Count);
                break;
            case TrimBimDocument trimBim:
                Add("objectGuids", trimBim.ObjectGuidCount);
                try
                {
                    importMetadata = trimBim.ReadImportMetadata().ToArray();
                    var layers = trimBim.ReadGeometryLayerNames();
                    if (layers.Count > 0) Add("geometryLayers", layers);
                }
                catch (InvalidDataException e)
                {
                    error = e.Message;
                }
                break;
            case LegacyReferenceLayersDocument layers:
                Add("layers", layers.Layers.Count);
                Add("geometryLayers", layers.Layers.Select(layer => layer.Name));
                break;
            case LegacyReferenceMaterialsDocument materials:
                Add("materials", materials.Materials.Count);
                break;
            case LegacyReferenceInstancesDocument instances:
                Add("instances", instances.Instances.Count);
                break;
            case LegacyReferenceObjectsDocument objects:
                Add("objects", objects.Objects.Count);
                Add("ifcGlobalIds", objects.Objects.Count(item => item.IfcGlobalId is not null));
                Add("ifcTypes", objects.Objects.Count(item => item.IfcTypeName is not null));
                Add("storeys", objects.Objects.Count(item => item.IfcTypeName == "IFCBUILDINGSTOREY"));
                Add("orientedBounds", objects.OrientedBounds.Count);
                Add("objectMeasurements", objects.Measurements.Count);
                Add("diagonalBounds", objects.DiagonalBounds.Count);
                break;
            case LegacyReferenceHierarchyDocument hierarchy:
                Add("relationships", hierarchy.Relations.Count);
                break;
            case LegacyReferenceAttributesDocument attributes:
                Add("ifcGlobalIds", attributes.IfcGlobalIds.Count);
                Add("objectLabels", attributes.Labels.Count);
                Add("materialNames", attributes.MaterialNames.Count);
                Add("propertySets", attributes.PropertySets.Count);
                Add("calculatedGeometryValues", attributes.CalculatedGeometryValues.Count);
                Add("circularHollowExtrusions", attributes.CircularHollowExtrusions.Count);
                Add("circularExtrusions", attributes.CircularExtrusions.Count);
                Add("rectangularExtrusions", attributes.RectangularExtrusions.Count);
                Add("iSectionExtrusions", attributes.ISectionExtrusions.Count);
                Add("angleExtrusions", attributes.AngleExtrusions.Count);
                Add("channelExtrusions", attributes.ChannelExtrusions.Count);
                Add("customExtrusions", attributes.CustomExtrusions.Count);
                Add("coordinateReferences", attributes.CoordinateReferences.Count);
                Add("gridAxes", attributes.GridAxes.Count);
                break;
            case LegacyReferenceDefinitionsDocument definitions:
                Add("polygonMeshes", definitions.Meshes.Count);
                Add("curveSets", definitions.CurveSets.Count);
                Add("unsupportedDefinitions", definitions.UnsupportedDefinitionCount);
                break;
            case LegacyReferenceDrawablesDocument drawables:
                Add("drawables", drawables.Links.Count);
                break;
            case LegacyReferenceZKitDocument zkit:
                Add("meshes", zkit.Meshes.Count(item => item.TriangleCornerIndices.Count != 0));
                Add("lineSets", zkit.Meshes.Count(item => item.LineVertexIndices.Count != 0));
                Add("curveSets", zkit.CurveSets.Count);
                Add("unsupportedDrawables", zkit.UnsupportedDrawableCount);
                break;
            case LegacyReferenceTexturesDocument textures:
                Add("textures", textures.Textures.Count);
                break;
            case LegacyReferenceSolidsDocument solids:
                Add("solids", solids.Solids.Count);
                Add("solidFaces", solids.Solids.Sum(solid => (long)solid.Polygons.Count(polygon => polygon.OuterContourIndex == null)));
                Add("solidHoleContours", solids.Solids.Sum(solid => (long)solid.Polygons.Count(polygon => polygon.OuterContourIndex != null)));
                Add("unsupportedRecords", solids.UnsupportedRecordCount);
                break;
            case LegacyReferenceInfoDocument referenceInfo:
                Add("importMessages", referenceInfo.ImportMessages.Count);
                Add("classCounts", referenceInfo.ClassCounts.Count);
                if (referenceInfo.PrimitiveCounts is { } primitives)
                {
                    Add("zKitTriangles", primitives.Triangles);
                    Add("zKitFirstEdges", primitives.FirstEdges);
                    Add("zKitSecondEdges", primitives.SecondEdges);
                    Add("zKitLines", primitives.Lines);
                }
                Add("hasSavedBounds", referenceInfo.SavedBounds.HasValue);
                Add("unsupportedRecords", referenceInfo.UnsupportedRecordCount);
                break;
            case IdRangeDocument ranges:
                Add("next", ranges.Next);
                Add("ranges", ranges.Ranges.Count);
                break;
            case HistoryDocument history:
                Add("pageSize", history.PageSize);
                Add("pageCount", history.PageCount);
                Add("length", history.Length);
                break;
            case DbvDocument dbv:
                Add("name", dbv.Name);
                Add("records", dbv.GuidRecords.Count);
                Add("sections", dbv.Sections.Count);
                Add("rows", dbv.Sections.Sum(s => (long)s.Rows.Count));
                break;
            case Nc1Document nc1:
                Add("blocks", nc1.Blocks.Select(b => b.Code).ToList());
                Add("mark", nc1.Mark);
                Add("material", nc1.Material);
                Add("quantity", nc1.Quantity);
                Add("profile", nc1.Profile);
                Add("length", nc1.Length);
                if (nc1.SecondaryLength is { } secondaryLength) Add("secondaryLength", secondaryLength);
                break;
            case TemplateDocument template:
                var (blocks, depth) = Measure(template.Root);
                Add("encoding", template.EncodingName);
                Add("rootKeyword", template.Root.Keyword);
                Add("instance", template.Root.Instance);
                Add("type", template.Root.GetValue("type")?.Text);
                Add("version", template.Root.GetValue("version")?.Text);
                Add("blocks", blocks);
                Add("maxDepth", depth);
                break;
            case ObjectRepresentationDocument representation:
                Add("encoding", representation.EncodingName);
                Add("version", representation.Version);
                Add("rules", representation.Rules.Count);
                break;
            case ModelViewPresetDocument viewPreset:
                Add("encoding", viewPreset.EncodingName);
                Add("viewName", viewPreset.ViewName);
                Add("filterName", viewPreset.FilterName);
                Add("representationName", viewPreset.RepresentationName);
                Add("representationEnabled", viewPreset.RepresentationEnabled);
                Add("projection", viewPreset.Projection.ToString());
                Add("projectionEnabled", viewPreset.ProjectionEnabled);
                Add("depthUp", viewPreset.DepthUp);
                Add("depthDown", viewPreset.DepthDown);
                Add("depthUpEnabled", viewPreset.DepthUpEnabled);
                Add("depthDownEnabled", viewPreset.DepthDownEnabled);
                Add("planePointsEnabled", viewPreset.PlanePointsEnabled);
                if (viewPreset.PlanePoints is { } planePoints)
                    Add("planePoints", new[] { planePoints.First, planePoints.Second, planePoints.Third }
                        .Select(point => new[] { point.X, point.Y, point.Z }).ToArray());
                Add("gridVisible", viewPreset.GridVisible);
                Add("gridPlanesVisible", viewPreset.GridPlanesVisible);
                Add("pourBreaksVisible", viewPreset.PourBreaksVisible);
                Add("reinforcementVisible", viewPreset.ReinforcementVisible);
                Add("reinforcementInsideComponentsVisible", viewPreset.ReinforcementInsideComponentsVisible);
                break;
            case RectangularGridPresetDocument preset:
                Add("encoding", preset.EncodingName);
                Add("name", preset.Name);
                Add("coordinateX", preset.CoordinateX);
                Add("coordinateY", preset.CoordinateY);
                Add("coordinateZ", preset.CoordinateZ);
                Add("labelX", preset.LabelX);
                Add("labelY", preset.LabelY);
                Add("labelZ", preset.LabelZ);
                Add("magnetic", preset.IsMagnetic);
                Add("magneticEnabled", preset.MagneticEnabled);
                if (preset.Origin is { } origin)
                    Add("origin", new[] { origin.X, origin.Y, origin.Z });
                if (preset.Extensions is { } extensions)
                    Add("extensions", new[] { extensions.LeftX, extensions.RightX, extensions.LeftY,
                        extensions.RightY, extensions.LeftZ, extensions.RightZ });
                break;
            case RadialGridPresetDocument radial:
                Add("encoding", radial.EncodingName);
                Add("name", radial.Name);
                Add("radialCoordinates", radial.RadialCoordinates);
                Add("angularCoordinates", radial.AngularCoordinates);
                Add("elevationCoordinates", radial.ElevationCoordinates);
                Add("radialLabels", radial.RadialLabels);
                Add("angularLabels", radial.AngularLabels);
                Add("elevationLabels", radial.ElevationLabels);
                Add("magnetic", radial.IsMagnetic);
                Add("magneticEnabled", radial.MagneticEnabled);
                if (radial.Origin is { } radialOrigin)
                    Add("origin", new[] { radialOrigin.X, radialOrigin.Y, radialOrigin.Z });
                break;
            case GridLinePresetDocument line:
                Add("encoding", line.EncodingName);
                Add("label", line.Label);
                Add("depthInViewPlane", line.DepthInViewPlane);
                if (line.LeftBelow is { } leftBelow)
                    Add("leftBelow", new[] { leftBelow.First, leftBelow.Second });
                if (line.RightAbove is { } rightAbove)
                    Add("rightAbove", new[] { rightAbove.First, rightAbove.Second });
                Add("magnetic", line.IsMagnetic);
                Add("magneticEnabled", line.MagneticEnabled);
                Add("drawingVisibility", line.DrawingVisibility);
                Add("drawingVisibilityEnabled", line.DrawingVisibilityEnabled);
                break;
            case ObjectGroupDocument objectGroup:
                Add("encoding", objectGroup.EncodingName);
                Add("version", objectGroup.Version);
                Add("rules", objectGroup.Rules.Count);
                Add("enabledRules", objectGroup.Rules.Count(rule => rule.Enabled));
                break;
            case ReportDocument report:
                Add("encoding", report.EncodingName);
                Add("lines", report.Lines.Count);
                Add("pages", report.PageStarts.Count);
                Add("endsWithLineBreak", report.EndsWithLineBreak);
                break;
        }

        if (json)
        {
            Output.WriteJson(w, j =>
            {
                Output.WriteProperties(j, fields);
                if (importMetadata.Length > 0)
                    Output.WriteObjects(j, "importMetadata", ["name", "value"], importMetadata.Select(a => new object?[] { a.Name, a.Value }));
                Output.WriteProperties(j, [new("warnings", (string[])[.. doc.Warnings, .. infoWarnings])]);
            });
        }
        else
        {
            if (importMetadata.Length > 0)
                Add("importMetadata", importMetadata.Select(attribute => $"{attribute.Name}={attribute.Value}"));
            Add("warnings", doc.Warnings.Count + infoWarnings.Count);
            Output.WriteFields(w, fields);
        }
        return error;
    }

    private static void Tables(TextWriter w, TdbDocument doc, bool json)
    {
        IEnumerable<object?[]> rows = doc switch
        {
            Db1Document db1 => TableRows(db1.ReadTables()),
            DbvDocument dbv => TableRows(dbv.Sections),
            DrawingDatabaseDocument drawing => drawing.Sections.Select(s => new object?[]
                { s.Ordinal, new Hex(s.Offset), null, s.RowSize, s.Descriptors, s.Count, new Hex(s.End) }),
            _ => throw new WrongKindException($"'tables' needs a model database (.db1), DBV@ file, or type 0x23 drawing (.dg), not {doc.Kind}."),
        };

        if (json)
        {
            Output.WriteJson(w, j =>
            {
                Output.WriteProperties(j, [new("kind", doc.Kind.ToString())]);
                Output.WriteObjects(j, "sections", TableColumns, rows);
                Output.WriteProperties(j, [new("warnings", doc.Warnings)]);
            });
        }
        else Output.WriteTsv(w, TableColumns, rows);

        static IEnumerable<object?[]> TableRows(IReadOnlyList<TableSection> sections) => sections.Select(s => new object?[]
            { s.Ordinal, new Hex(s.Offset), s.Key, s.RowSize, s.Descriptors, s.Rows.Count, new Hex(s.End) });
    }

    private static void Text(TextWriter w, TdbDocument doc, bool json, bool poolSaveStamps)
    {
        if (doc is not Db1Document db1) throw new WrongKindException($"'text' needs a model database (.db1), not {doc.Kind}.");
        if (poolSaveStamps)
        {
            WritePoolSaveStamps(w, db1, json);
            return;
        }
        var sections = db1.ReadTextSections();

        // A save stamp may name people or machines, so only its date is shown, never its text.
        var chains = sections.SelectMany((s, i) => s.Chains.Select(c => new object?[]
        {
            i, c.HeadId, c.RowIds.Count, c.Text.Length, c.IsSaveStamp, c.SavedAt,
            c.IsSaveStamp ? null : Output.EscapeBytes(c.Text.Span),
        })).ToList();
        var orphans = sections.SelectMany((s, i) => s.OrphanRowIds.Select(id => new object?[] { i, id })).ToList();

        if (json)
        {
            Output.WriteJson(w, j =>
            {
                Output.WriteProperties(j, [new("kind", doc.Kind.ToString())]);
                Output.WriteObjects(j, "chains", TextColumns, chains);
                Output.WriteObjects(j, "orphans", OrphanColumns, orphans);
                Output.WriteProperties(j, [new("warnings", doc.Warnings)]);
            });
        }
        else
        {
            Output.WriteTsv(w, TextColumns, chains);
            foreach (var orphan in orphans) w.WriteLine($"{orphan[0]}\t-\torphan\t{orphan[1]}");
        }
    }

    private static void WriteHistory(TextWriter w, HistoryChanges history, bool json)
    {
        string[] revisionColumns = ["id", "storedTime", "isCommitted"];
        string[] actionColumns = ["revisionId", "itemId", "objectGuid", "objectType", "actionCode",
            "creationTimeGuid", "actionTimeGuid", "actionKind"];
        var revisions = history.Revisions.Select(r => new object?[] { r.Id, r.StoredTime, r.IsCommitted });
        var actions = history.ObjectActions.Select(a =>
            new object?[] { a.RevisionId, a.ItemId, a.ObjectGuid, a.ObjectType, a.ActionCode,
                a.CreationTimeGuid, a.ActionTimeGuid, a.Kind.ToString().ToLowerInvariant() });
        if (json)
        {
            Output.WriteJson(w, writer =>
            {
                Output.WriteObjects(writer, "revisions", revisionColumns, revisions);
                Output.WriteObjects(writer, "objectActions", actionColumns, actions);
            });
        }
        else
        {
            Output.WriteTsv(w, revisionColumns, revisions);
            w.WriteLine();
            Output.WriteTsv(w, actionColumns, actions);
        }
    }

    private static void WritePoolSaveStamps(TextWriter w, Db1Document doc, bool json)
    {
        var rows = doc.ReadPoolSaveStamps().Select(stamp => new object?[]
            { stamp.HeadId, new Hex(stamp.HeadOffset), stamp.SavedAt }).ToList();
        if (json)
        {
            Output.WriteJson(w, j =>
            {
                Output.WriteProperties(j, [new("kind", doc.Kind.ToString())]);
                Output.WriteObjects(j, "poolSaveStamps", PoolSaveStampColumns, rows);
                Output.WriteProperties(j, [new("warnings", doc.Warnings)]);
            });
        }
        else Output.WriteTsv(w, PoolSaveStampColumns, rows);
    }

    private static IReadOnlyList<string> Export(TextWriter w, TdbDocument doc, Command cmd)
    {
        if (cmd.ProjectMetadata && doc is not Db1Document)
            throw new UsageException("Option '--project-metadata' applies to native model JSON.");
        if (cmd.MaterialCatalogPath != null && doc is not Db1Document)
            throw new UsageException("Option '--material-catalog' applies to model databases (.db1).");
        if (cmd.TransparentParts && doc is not Db1Document)
            throw new UsageException("Option '--transparent-parts' applies to model databases (.db1).");
        if (cmd.IncludeModelViews && doc is not Db1Document)
            throw new UsageException(cmd.ModelViewId.HasValue
                ? "Option '--model-view' applies to model databases (.db1)."
                : "Option '--model-views' applies to model databases (.db1).");
        if (cmd.IncludeGridAxes && doc is not Db1Document)
            throw new UsageException("Option '--grid-axes' applies to model databases (.db1).");
        if (cmd.IncludeReferenceModels && doc is not Db1Document)
            throw new UsageException("Reference model options apply to model databases (.db1).");
        if (cmd.IncludeTaskSchedule && doc is not Db1Document)
            throw new UsageException("Task schedule options apply to model databases (.db1).");
        if (doc is DrawingSnapshotDocument snapshot)
            return ExportNativeJson(w, cmd, snapshot.ToJson, snapshot.WriteJson, "Drawing snapshot");
        if (doc is ProfileCatalogDocument catalog)
            return ExportNativeJson(w, cmd, catalog.ToJson, catalog.WriteJson, "Profile catalog");
        if (doc is MaterialCatalogDocument materials)
            return ExportNativeJson(w, cmd, materials.ToJson, materials.WriteJson, "Material catalog");
        if (doc is BoltCatalogDocument bolts)
            return ExportNativeJson(w, cmd, bolts.ToJson, bolts.WriteJson, "Bolt catalog");
        if (doc is BoltAssemblyCatalogDocument assemblies)
            return ExportNativeJson(w, cmd, assemblies.ToJson, assemblies.WriteJson, "Bolt assembly catalog");
        if (doc is ShapeDefinitionDocument shape)
            return ExportNativeJson(w, cmd, shape.ToJson, shape.WriteJson, "Shape definition");
        if (doc is ShapeGeometryDocument geometry)
            return ExportNativeJson(w, cmd, geometry.ToJson, geometry.WriteJson, "Shape geometry");
        if (doc is TrimBimDocument trimBim)
            return ExportTrimBim(w, trimBim, cmd);

        var geometryWarnings = new List<string>();
        if (doc is not Db1Document db1)
            throw new WrongKindException($"'export' needs a model database (.db1), drawing snapshot (.dg.dpm), catalog (profdb.bin, matdb.bin, screwdb.db, assdb.db) or shape file, not {doc.Kind}.");
        var model = db1.ReadModel();
        model.ValidateFiniteNumbers();

        if (cmd.Ifc)
        {
            int boxes = model.Parts.Count(HasIfcProxyBox);
            if (boxes > 0)
                geometryWarnings.Add(ProxyBoxWarning(boxes, model.Parts.Count(part => !part.IsCuttingOperand)));
            if (cmd.OutputPath != null)
            {
                WriteFileAtomically(cmd.Path, cmd.OutputPath, tmp => model.WriteIfc(tmp));
            }
            else
            {
                w.Write(model.ToIfc());
            }
        }
        else if (cmd.Html || cmd.SceneJson)
        {
            RequireSceneOutputPath(cmd);
            var options = SceneOptions(cmd);
            var viewAttributeInputs = new List<string>();
            if (cmd.IncludeModelViews)
            {
                options.ModelViews = SelectModelViews(db1.ReadModelViews(), cmd.ModelViewId);
                if (cmd.Html)
                    viewAttributeInputs.AddRange(LoadModelViewFilters(cmd, options, geometryWarnings));
                viewAttributeInputs.AddRange(LoadObjectRepresentation(cmd, options, geometryWarnings));
            }
            if (LoadViewMaterialCatalog(cmd, options, geometryWarnings) is { } materialCatalogInput)
                viewAttributeInputs.Add(materialCatalogInput);
            if (cmd.IncludeGridAxes) options.GridPlanes = db1.ReadGridPlaneGeometry();
            var sceneResult = TdbSceneReader.Read(model, options);
            if (cmd.ModelViewId is int viewId && !sceneResult.ViewpointBounds.ContainsKey(viewId.ToString(CultureInfo.InvariantCulture)))
                throw new InvalidDataException("The selected model view does not define a usable camera.");
            if (cmd.TaskScenarioId is int scenario && sceneResult.Document.Schedules.Count == 0)
                throw new UsageException(string.Create(CultureInfo.InvariantCulture, $"No saved tasks were found for scenario {scenario}."));
            if (cmd.Html && sceneResult.Document.Schedules.Count > 1)
            {
                string scenarios = string.Join(", ", model.Tasks.Select(task => task.ScenarioId.GetValueOrDefault())
                    .Distinct().Select(id => id.ToString(CultureInfo.InvariantCulture)));
                throw new UsageException($"HTML shows one planning scenario. Select '--task-scenario <id>' from the saved scenario IDs ({scenarios}).");
            }
            geometryWarnings.AddRange(SceneGeometryWarnings(sceneResult));
            geometryWarnings.AddRange(sceneResult.Diagnostics.Where(d => d.Severity == SceneSeverity.Warning &&
                (d.Code.StartsWith("reference-", StringComparison.Ordinal) ||
                    d.Code.StartsWith("task-schedule-", StringComparison.Ordinal) ||
                    d.Code is "view-filter-unsupported" or "representation-unsupported"))
                .Select(d => d.Message));
            WriteScene(w, sceneResult.Document, sceneResult.Diagnostics, cmd, ReferenceInputs(model, cmd, sceneResult.ReferenceCacheFiles),
                sceneResult.ViewpointBounds, sceneResult.ViewpointHiddenElements, viewAttributeInputs);
        }
        else
        {
            if (cmd.OutputPath != null)
            {
                WriteFileAtomically(cmd.Path, cmd.OutputPath, tmp =>
                {
                    using var fs = File.Create(tmp);
                    model.WriteJson(fs, cmd.Indent, cmd.ProjectMetadata);
                });
            }
            else
            {
                w.WriteLine(model.ToJson(cmd.Indent, cmd.ProjectMetadata));
            }
        }
        return geometryWarnings;
    }

    private static IReadOnlyList<string> ExportTrimBim(TextWriter w, TrimBimDocument document, Command cmd)
    {
        if (!cmd.SceneJson && !cmd.Html)
            throw new WrongKindException("TrimBIM export supports scene JSON and HTML.");
        if (cmd.ProfileCatalogPath != null || cmd.ShapeCatalogPaths.Length > 0 || cmd.ReinforcementCatalogPath != null ||
            cmd.ReinforcementModelOptionsPath != null)
            throw new UsageException("Model catalogs and reinforcement options apply to model databases (.db1).");
        RequireSceneOutputPath(cmd);
        var result = TrimBimSceneReader.Read(document, Path.GetFileName(cmd.Path));
        WriteScene(w, result.Document, result.Diagnostics, cmd);
        return result.Diagnostics.Where(d => d.Severity == SceneSeverity.Warning).Select(d => d.Message).ToArray();
    }

    private static void RequireSceneOutputPath(Command cmd)
    {
        if (cmd.Html && cmd.OutputPath == null)
            throw new UsageException("HTML viewer export requires an output file path (e.g. 'tdbio export model.db1 viewer.html').");
    }

    private static void WriteScene(TextWriter w, SceneDocument scene, IReadOnlyList<SceneDiagnostic> diagnostics, Command cmd,
        IReadOnlyList<string>? referenceInputs = null, IReadOnlyDictionary<string, BoundingBox3d>? viewpointBounds = null,
        IReadOnlyDictionary<string, IReadOnlyList<long>>? viewpointHiddenElements = null,
        IReadOnlyList<string>? viewAttributeInputs = null)
    {
        if (diagnostics.FirstOrDefault(d => d.Severity == SceneSeverity.Error) is { } error)
            throw new InvalidDataException(error.Message);

        if (cmd.OutputPath != null)
        {
            WriteFileAtomically(cmd.Path, cmd.OutputPath, tmp =>
            {
                if (cmd.Html)
                {
                    var viewer = new ViewerDocument(scene);
                    if (viewpointBounds is not null)
                        foreach (var (id, bounds) in viewpointBounds)
                        {
                            viewer.ViewpointStates.Add(id, new ViewerViewpointState
                            {
                                SectionBox = new(bounds.Min, bounds.Max),
                                HiddenElementIds = viewpointHiddenElements?.GetValueOrDefault(id)?.ToList(),
                            });
                        }
                    HtmlViewerExporter.Save(viewer, tmp);
                }
                else
                {
                    using var stream = File.Create(tmp);
                    WriteJson(stream);
                }
            }, cmd.ProfileCatalogPath, cmd.ShapeCatalogPaths, cmd.ReinforcementCatalogPath,
                cmd.ReinforcementModelOptionsPath, referenceInputs, viewAttributeInputs);
        }
        else
        {
            Output.WriteUtf8Line(w, WriteJson);
        }

        void WriteJson(Stream stream)
        {
            if (cmd.Indent)
            {
                var options = SceneJson.CreateOptions();
                options.WriteIndented = true;
                System.Text.Json.JsonSerializer.Serialize(stream, scene, options);
            }
            else
            {
                SceneJson.Write(scene, stream);
            }
        }
    }

    private static TdbSceneOptions SceneOptions(Command cmd)
    {
        var options = new TdbSceneOptions
        {
            ModelKey = Path.GetFileNameWithoutExtension(cmd.Path),
            TransparentParts = cmd.TransparentParts,
            IncludeTaskSchedule = cmd.IncludeTaskSchedule,
            TaskScenarioId = cmd.TaskScenarioId,
        };
        if (cmd.IncludeReferenceModels)
        {
            options.IncludeReferenceModels = true;
            options.IncludeReferenceGridAxes = cmd.IncludeGridAxes;
            options.ReferenceModelDirectory = Path.GetDirectoryName(Path.GetFullPath(cmd.Path));
            if (cmd.ReferenceVisibilityPath is { } visibility)
                options.VisibleReferenceModelGuids = ReferenceModelVisibility.ReadVisibleGuids(File.ReadAllBytes(visibility));
        }
        if (cmd.ProfileCatalogPath is { } path)
            options.ProfileCatalog = TdbFile.Open(path) as ProfileCatalogDocument
                ?? throw new WrongKindException("Option '--profile-catalog' needs a supported profile catalog.");
        if (cmd.ShapeCatalogPaths.Length == 1)
            options.ShapeCatalog = ShapeCatalog.Open(cmd.ShapeCatalogPaths[0]);
        else if (cmd.ShapeCatalogPaths.Length > 1)
            options.ShapeCatalog = ShapeCatalog.OpenSearchPath(cmd.ShapeCatalogPaths);
        if (cmd.ReinforcementCatalogPath is { } rebarCatalog)
            options.ReinforcementCatalog = ReinforcementCatalog.Read(rebarCatalog);
        if (cmd.ReinforcementModelOptionsPath is { } rebarOptions)
            options.ReinforcementModelOptions = TdbFile.Open(rebarOptions) is DbvDocument { Name: "EnvModelOptions", DomainId: 2 } modelOptions
                ? modelOptions
                : throw new WrongKindException("Option '--rebar-model-options' needs an EnvModelOptions database.");
        return options;
    }

    private static IReadOnlyList<ModelViewRow> SelectModelViews(IReadOnlyList<ModelViewRow> views, int? viewId)
    {
        if (viewId is not int id) return views;
        var matches = views.Where(view => view.Id == id).ToArray();
        if (matches is not [var selected] || string.IsNullOrWhiteSpace(selected.Name))
            throw new UsageException(string.Create(CultureInfo.InvariantCulture, $"No unique named model view was found for ID {id}."));
        return matches;
    }

    private static IReadOnlyList<string> LoadModelViewFilters(Command cmd, TdbSceneOptions options, List<string> warnings)
    {
        var requested = options.ModelViews!.Where(view => !string.IsNullOrWhiteSpace(view.Name) &&
            !string.IsNullOrWhiteSpace(view.FilterName)).ToLookup(view => view.FilterName, StringComparer.Ordinal);
        if (requested.Count == 0) return [];
        var files = LocalAttributes(cmd.Path, ".VObjGrp");
        var groups = new Dictionary<string, ObjectGroupDocument>(StringComparer.Ordinal);
        var inputs = new List<string>();
        foreach (var request in requested)
        {
            string[] candidates = files[request.Key].ToArray();
            inputs.AddRange(candidates);
            try
            {
                if (candidates.Length == 0 && request.Key == "standard") continue;
                if (candidates.Length != 1)
                    throw new InvalidDataException(candidates.Length == 0
                        ? "No corresponding .VObjGrp file was found in the model attributes folder."
                        : "More than one corresponding .VObjGrp file was found in the model attributes folder.");
                if (TdbFile.Open(candidates[0], new TdbReadOptions { TextEncoding = cmd.Encoding }) is not ObjectGroupDocument group)
                    throw new InvalidDataException("The corresponding .VObjGrp file is not an object group definition.");
                groups.Add(request.Key, group);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException)
            {
                foreach (var view in request)
                    warnings.Add($"The saved object group filter on model view {view.Id} could not be read. {error.Message}");
            }
        }
        options.ModelViewFilters = groups;
        return inputs;
    }

    private static IReadOnlyList<string> LoadObjectRepresentation(Command cmd, TdbSceneOptions options, List<string> warnings)
    {
        string[] names = options.ModelViews!.Where(view => !string.IsNullOrWhiteSpace(view.Name))
            .Select(view => view.RepresentationName).Distinct(StringComparer.Ordinal).ToArray();
        if (names is not [var name])
        {
            if (names.Any(value => !string.IsNullOrWhiteSpace(value) && value != "standard"))
                warnings.Add("Saved model views use different object representations. The export uses the default scene colors.");
            return [];
        }
        if (string.IsNullOrWhiteSpace(name)) return [];

        string[] matches = LocalAttributes(cmd.Path, ".rep")[name].ToArray();
        if (matches.Length == 0 && name == "standard") return [];
        var inputs = matches.ToList();
        var readOptions = new TdbReadOptions { TextEncoding = cmd.Encoding };
        try
        {
            if (matches.Length != 1)
                throw new InvalidDataException("The saved object representation requires a unique local .rep file.");
            if (TdbFile.Open(matches[0], readOptions) is not ObjectRepresentationDocument document)
                throw new InvalidDataException("The local .rep file is not an object representation.");

            var groups = new Dictionary<string, ObjectGroupDocument>(StringComparer.Ordinal);
            var groupFiles = LocalAttributes(cmd.Path, ".PObjGrp");
            foreach (string groupName in document.Rules.Where(rule => rule.VisibilityCode != -1 && rule.GroupName != "All")
                .Select(rule => rule.GroupName).Distinct(StringComparer.Ordinal))
            {
                string[] members = groupFiles[groupName].ToArray();
                inputs.AddRange(members);
                if (members is not [var member] || TdbFile.Open(member, readOptions) is not ObjectGroupDocument group)
                    throw new InvalidDataException("The saved object representation requires a unique local definition for each group.");
                groups.Add(groupName, group);
            }
            options.ObjectRepresentation = document;
            options.RepresentationGroups = groups;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            warnings.Add($"The saved object representation could not be read. {error.Message}");
        }
        return inputs;
    }

    private static string? LoadViewMaterialCatalog(Command cmd, TdbSceneOptions options, List<string> warnings)
    {
        if (cmd.MaterialCatalogPath is { } explicitPath)
        {
            options.MaterialCatalog = ReadCatalog(explicitPath);
            return explicitPath;
        }

        var groups = (options.ModelViewFilters?.Values ?? []).Concat(options.RepresentationGroups?.Values ?? []);
        if (!groups.Any(group => group.RequiresMaterialCatalog)) return null;

        string directory = Path.GetDirectoryName(Path.GetFullPath(cmd.Path))!;
        string path = Path.Combine(directory, "matdb.bin");
        if (!File.Exists(path)) return null;
        try
        {
            options.MaterialCatalog = ReadCatalog(path);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or WrongKindException
            or IOException or UnauthorizedAccessException)
        {
            warnings.Add($"The model's material catalog could not be read. {error.Message}");
        }

        return path;

        MaterialCatalogDocument ReadCatalog(string catalogPath) =>
            TdbFile.Open(catalogPath, new TdbReadOptions { TextEncoding = cmd.Encoding }) as MaterialCatalogDocument
                ?? throw new WrongKindException("Expected a supported material catalog (matdb.bin).");
    }

    private static ILookup<string, string> LocalAttributes(string modelPath, string extension)
    {
        string folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(modelPath))!, "attributes");
        IEnumerable<string> files = Directory.Exists(folder) ? Directory.EnumerateFiles(folder) : [];
        return files.Where(file => Path.GetExtension(file).Equals(extension, StringComparison.OrdinalIgnoreCase))
            .ToLookup(file => Path.GetFileNameWithoutExtension(file), StringComparer.Ordinal);
    }

    private static IReadOnlyList<string>? ReferenceInputs(TeklaModel model, Command cmd, IReadOnlyList<string> readCacheFiles)
    {
        if (!cmd.IncludeReferenceModels || cmd.OutputPath == null) return null;
        string directory = Path.GetDirectoryName(Path.GetFullPath(cmd.Path))!;
        var inputs = model.ReferenceModels.SelectMany(reference => model.GetReferenceModelRevisions(reference.Id))
            .Where(revision => revision.IsCurrentRevision)
            .Select(revision => revision.CachedTrimBimRelativePath)
            .OfType<string>().Select(path => Path.Combine(directory, path))
            .Concat(readCacheFiles).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (cmd.ReferenceVisibilityPath is { } visibility) inputs.Add(visibility);
        return inputs;
    }

    private static IReadOnlyList<string> ExportNativeJson(TextWriter w, Command cmd,
        Func<bool, string> toJson, Action<Stream, bool> writeJson, string format)
    {
        if (cmd.Ifc || cmd.SceneJson || cmd.Html)
            throw new WrongKindException($"{format} export supports native JSON.");
        if (cmd.OutputPath != null)
        {
            WriteFileAtomically(cmd.Path, cmd.OutputPath, tmp =>
            {
                using var stream = File.Create(tmp);
                writeJson(stream, cmd.Indent);
            });
        }
        else
        {
            w.WriteLine(toJson(cmd.Indent));
        }
        return [];
    }

    // The parts the IFC output gives a body: those with two points at least 0.001 mm apart.
    // The IFC export draws a box for every exported part with an axis, except a parametric profile outline with finite
    // corners or placed rectangular stock whose outline survives the written representation at the default metre scale.
    private static bool HasIfcProxyBox(ModelPart part)
    {
        if (part.IsCuttingOperand || part.StartPoint is not { } start || part.EndPoint is not { } end) return false;
        if (Internal.Export.IfcRoundStock.Resolve(part, IfcMetreScale) is not null || HasIfcOutlineBody(part)) return false;
        double dx = end.X - start.X, dy = end.Y - start.Y, dz = end.Z - start.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz) >= 0.001;
    }

    private const double IfcMetreScale = 0.001;
    private const double IfcRepresentationPrecision = 1e-5;

    // The exporter's outline acceptance decision for the default IFC options, including its fallback to the proxy box.
    private static bool HasIfcOutlineBody(ModelPart part)
    {
        if (part.ResolveParametricProfileMemberGeometry() is { } parametric)
        {
            var outline = parametric.Outline;
            int count = outline.Boundary.Count;
            if (outline.OuterCircle is not null || outline.Holes.Count != 0 || count < 3)
                return false;
            double area = OutlineArea(outline.Boundary);
            double handedness = CrossDot(parametric.SectionXAxis, parametric.SectionYAxis, parametric.Axis);
            if (!(Math.Abs(area) > 0) || !(Math.Abs(handedness) > 0.5))
                return false;
            bool forward = area * handedness > 0;
            return OutlineSurvives(parametric.StartOrigin, parametric.EndOrigin, parametric.SectionXAxis,
                parametric.SectionYAxis, parametric.Axis, outline.Boundary, forward, requirePrecision: false);
        }
        if (part.ResolveRectangularMemberGeometry() is { } rectangular)
        {
            double h = rectangular.Section.Height / 2, b = rectangular.Section.Width / 2;
            ProfileCatalogPoint[] boundary = [new(-b, -h), new(b, -h), new(b, h), new(-b, h)];
            double area = OutlineArea(boundary);
            double handedness = CrossDot(rectangular.WidthAxis, rectangular.HeightAxis, rectangular.Axis);
            if (!(Math.Abs(area) > 0) || !(Math.Abs(handedness) > 0.5))
                return false;
            bool forward = area * handedness > 0;
            return OutlineSurvives(rectangular.StartCenter, rectangular.EndCenter, rectangular.WidthAxis,
                rectangular.HeightAxis, rectangular.Axis, boundary, forward, requirePrecision: true);
        }
        return false;
    }

    private static double OutlineArea(IReadOnlyList<ProfileCatalogPoint> boundary)
    {
        double area = 0;
        int count = boundary.Count;
        for (int i = 0; i < count; i++)
        {
            var (a, b) = (boundary[i], boundary[(i + 1) % count]);
            area += a.X * b.Y - b.X * a.Y;
        }
        return area;
    }

    private static double CrossDot(ModelVector3D first, ModelVector3D second, ModelVector3D axis)
    {
        double x = first.Y * second.Z - first.Z * second.Y;
        double y = first.Z * second.X - first.X * second.Z;
        double z = first.X * second.Y - first.Y * second.X;
        return x * axis.X + y * axis.Y + z * axis.Z;
    }

    private static bool OutlineSurvives(ModelVector3D startOrigin, ModelVector3D endOrigin,
        ModelVector3D x, ModelVector3D y, ModelVector3D axis, IReadOnlyList<ProfileCatalogPoint> boundary, bool forward,
        bool requirePrecision)
    {
        int count = boundary.Count;
        var start = new ModelVector3D[count];
        var end = new ModelVector3D[count];
        for (int i = 0; i < count; i++)
        {
            var point = boundary[forward ? i : count - 1 - i];
            if (!TryWrittenPoint(startOrigin, point, x, y, out start[i]) ||
                !TryWrittenPoint(endOrigin, point, x, y, out end[i]))
                return false;
        }
        if (!requirePrecision)
            return true;

        for (int i = 0; i < count; i++)
        {
            if (!(Distance(start[i], end[i]) > IfcRepresentationPrecision))
                return false;
        }

        return CapSurvives(start, x, y, axis) && CapSurvives(end, x, y, axis);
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
            if (!(Distance(cap[i], next) > IfcRepresentationPrecision))
                return false;

            var a = RelativeTo(cap[i], first);
            var b = RelativeTo(next, first);
            area += CrossDot(a, b, axis);
            double ax = Dot(a, x), ay = Dot(a, y);
            minX = Math.Min(minX, ax);
            maxX = Math.Max(maxX, ax);
            minY = Math.Min(minY, ay);
            maxY = Math.Max(maxY, ay);
        }
        return maxX - minX > IfcRepresentationPrecision && maxY - minY > IfcRepresentationPrecision &&
            area > 0;
    }

    private static bool TryWrittenPoint(ModelVector3D origin, ProfileCatalogPoint point,
        ModelVector3D x, ModelVector3D y, out ModelVector3D written)
    {
        double px = (origin.X + x.X * point.X + y.X * point.Y) * IfcMetreScale;
        double py = (origin.Y + x.Y * point.X + y.Y * point.Y) * IfcMetreScale;
        double pz = (origin.Z + x.Z * point.X + y.Z * point.Y) * IfcMetreScale;
        if (!double.IsFinite(px) || !double.IsFinite(py) || !double.IsFinite(pz))
        {
            written = default;
            return false;
        }
        written = new(Written(px), Written(py), Written(pz));
        return true;
    }

    // The coordinate text StepWriter.Real writes for IFC points, read back as a double.
    private static double Written(double value)
    {
        string text = value.ToString("0.######", CultureInfo.InvariantCulture);
        if (!text.Contains('.')) text += ".";
        if (text.EndsWith('.')) text += "0";
        return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static ModelVector3D RelativeTo(ModelVector3D point, ModelVector3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);

    private static double Dot(ModelVector3D a, ModelVector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static double Distance(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z);

    // The warning lines for the geometry of a scene conversion: one line for the proxy boxes, then for the parts with
    // fallback dimensions and for those without a usable geometry a summary line and one detail line per part, up to
    // DetailLimit parts per kind. Without the 'tdbio: warning: ' prefix; the caller adds it when the lines are written to
    // standard error.
    private const int DetailLimit = 20;

    private static string ProxyBoxWarning(int boxes, int parts) => string.Create(CultureInfo.InvariantCulture,
        $"{boxes} of {parts} {Noun(parts, "part", "parts")} {Noun(boxes, "uses", "use")} rectangular proxy boxes instead of decoded Tekla solids; the meshes are for viewing, not for measurements.");

    internal static IReadOnlyList<string> SceneGeometryWarnings(TdbSceneResult result)
    {
        var lines = new List<string>();
        var fallback = new List<TdbGeometryDiagnostic>();
        var none = new List<TdbGeometryDiagnostic>();
        foreach (var d in result.GeometryDiagnostics)
        {
            switch (d.Kind)
            {
                case TdbGeometryDiagnosticKind.FallbackDimensions: fallback.Add(d); break;
                case TdbGeometryDiagnosticKind.NoGeometry: none.Add(d); break;
            }
        }
        if (result.ProxyBoxCount > 0) lines.Add(ProxyBoxWarning(result.ProxyBoxCount, result.PartCount));
        AddDetails(lines, fallback, Noun(fallback.Count, "part uses", "parts use") + " the default dimensions of 150x150 mm because none were read from the profile name:");
        AddDetails(lines, none, Noun(none.Count, "part has", "parts have") + " no usable geometry:");
        return lines;
    }

    // The summary of one kind of geometry findings and its per-part detail lines, capped at DetailLimit.
    private static void AddDetails(List<string> lines, List<TdbGeometryDiagnostic> found, string summary)
    {
        if (found.Count == 0)
        {
            return;
        }
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{found.Count} {summary}"));
        lines.AddRange(found.Take(DetailLimit).Select(d => "  " + d.Message));
        if (found.Count > DetailLimit)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"  and {found.Count - DetailLimit} more parts; the full list is in TdbSceneResult.GeometryDiagnostics."));
        }
    }

    private static string Noun(int count, string singular, string plural) => count == 1 ? singular : plural;

    private static void WriteFileAtomically(string inputPath, string outputPath, Action<string> writeAction,
        string? catalogPath = null, IReadOnlyList<string>? shapeCatalogPaths = null, string? reinforcementCatalogPath = null,
        string? reinforcementModelOptionsPath = null, IReadOnlyList<string>? referenceInputs = null,
        IReadOnlyList<string>? viewAttributeInputs = null)
    {
        CheckInputPaths();

        string fullPath = Path.GetFullPath(outputPath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(dir))
        {
            dir = ".";
        }
        // Checked here, because creating the temporary folder would also create the missing ones above it.
        if (!Directory.Exists(dir))
        {
            throw new DirectoryNotFoundException($"The output folder '{dir}' does not exist.");
        }
        // The temporary file has the output's own name in a folder of its own: IFC writes that name into its header.
        string tempFolder = Path.Combine(dir, $".{Guid.NewGuid():N}.tmp");
        string tempPath = Path.Combine(tempFolder, Path.GetFileName(fullPath));
        Directory.CreateDirectory(tempFolder);
        try
        {
            // The umask applies to the new folder and can leave even its owner unable to create a file in it.
            if (!OperatingSystem.IsWindows())
            {
                const UnixFileMode ownerRights = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
                UnixFileMode mode = File.GetUnixFileMode(tempFolder);
                if ((mode & ownerRights) != ownerRights) File.SetUnixFileMode(tempFolder, mode | ownerRights);
            }
            writeAction(tempPath);
            CheckInputPaths();
            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { /* ignore temp cleanup error */ }
        }

        void CheckInputPaths()
        {
            if (AreSameFile(inputPath, outputPath))
                throw new UsageException("The output file path must not be the same as the input file.");
            if (catalogPath != null && AreSameFile(catalogPath, outputPath))
                throw new UsageException("The output file path must not be the same as the profile catalog.");
            if (reinforcementCatalogPath != null && AreSameFile(reinforcementCatalogPath, outputPath))
                throw new UsageException("The output file path must not be the same as the reinforcement catalog.");
            if (reinforcementModelOptionsPath != null && AreSameFile(reinforcementModelOptionsPath, outputPath))
                throw new UsageException("The output file path must not be the same as the reinforcement model options.");
            if (referenceInputs?.Any(path => AreSameFile(path, outputPath)) == true)
                throw new UsageException("The output file path must not be the same as a reference cache or visibility file.");
            if (viewAttributeInputs?.Any(path => AreSameFile(path, outputPath)) == true)
                throw new UsageException("The output file path must not be the same as a model view attribute file.");
            if (File.Exists(outputPath) && shapeCatalogPaths?.Any(root => Directory.Exists(root)
                ? OverwritesShapeFile(root, "Shapes") || OverwritesShapeFile(root, "ShapeGeometries")
                : AreSameFile(root, outputPath)) == true)
                throw new UsageException("The output file path must not be the same as a shape catalog file.");
        }

        bool OverwritesShapeFile(string root, string folder)
        {
            try
            {
                return Directory.EnumerateFiles(Path.Combine(root, folder)).Any(file => AreSameFile(file, outputPath));
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }
        }
    }

    internal static string ResolveCanonicalPath(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root))
        {
            return fullPath;
        }

        string remaining = fullPath[root.Length..];
        string current = root;
        string[] segments = remaining.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

        foreach (string segment in segments)
        {
            current = Path.Combine(current, segment);
            if (Directory.Exists(current))
            {
                try
                {
                    var target = Directory.ResolveLinkTarget(current, returnFinalTarget: true);
                    if (target != null)
                    {
                        current = target.FullName;
                    }
                }
                catch (IOException) { }
            }
            else if (File.Exists(current))
            {
                try
                {
                    var target = File.ResolveLinkTarget(current, returnFinalTarget: true);
                    if (target != null)
                    {
                        current = target.FullName;
                    }
                }
                catch (IOException) { }
            }
        }

        return Path.GetFullPath(current);
    }

    internal static bool AreSameFile(string path1, string path2)
    {
        string r1 = ResolveCanonicalPath(path1);
        string r2 = ResolveCanonicalPath(path2);
        if (string.Equals(r1, r2, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            return true;
        }

        if (File.Exists(path1) && File.Exists(path2))
        {
            try
            {
                var f1 = new FileInfo(path1);
                var f2 = new FileInfo(path2);
                string? t1 = f1.ResolveLinkTarget(true)?.FullName;
                string? t2 = f2.ResolveLinkTarget(true)?.FullName;
                string comp1 = t1 != null ? ResolveCanonicalPath(t1) : r1;
                string comp2 = t2 != null ? ResolveCanonicalPath(t2) : r2;
                if (string.Equals(comp1, comp2, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    return true;
                }
            }
            catch (IOException) { }

            if (OperatingSystem.IsWindows())
            {
                try
                {
                    using var s1 = new FileStream(path1, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var s2 = new FileStream(path2, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (GetFileInformationByHandle(s1.SafeFileHandle.DangerousGetHandle(), out var i1) &&
                        GetFileInformationByHandle(s2.SafeFileHandle.DangerousGetHandle(), out var i2))
                    {
                        if (i1.VolumeSerialNumber == i2.VolumeSerialNumber &&
                            i1.FileIndexHigh == i2.FileIndexHigh &&
                            i1.FileIndexLow == i2.FileIndexLow)
                        {
                            return true;
                        }
                    }
                }
                catch (Exception) { }
            }
        }

        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BY_HANDLE_FILE_INFORMATION
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(IntPtr hFile, out BY_HANDLE_FILE_INFORMATION lpFileInformation);

    // The number of blocks below the root and the deepest level (the root is level 0).
    private static (int Blocks, int Depth) Measure(TemplateBlock block)
    {
        int blocks = 0, depth = 0;
        foreach (var child in block.Blocks)
        {
            var (n, d) = Measure(child);
            blocks += 1 + n;
            depth = Math.Max(depth, d + 1);
        }
        return (blocks, depth);
    }
}
