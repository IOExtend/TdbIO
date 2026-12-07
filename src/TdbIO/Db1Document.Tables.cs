using TdbIO.Internal;

namespace TdbIO;

public sealed partial class Db1Document
{
    /// <summary>Reads the table sections of the model database, from the first section to the end of
    /// <see cref="Payload"/>, which they must fill exactly. The rows are a view over the payload, so large tables cost no
    /// memory per row. Builds a new list on each call.</summary>
    /// <returns>The sections in file order: first the sections without a key, then the ones with a key.</returns>
    /// <exception cref="InvalidDataException">A section is malformed or cut, a section without a key follows one with a key,
    /// or bytes are left after the last section. The message names the section and the offset.</exception>
    public IReadOnlyList<TableSection> ReadTables() =>
        SectionWalker.Walk(Payload, SectionWalker.FindFirstSection(Payload.Span, SectionSearchStart), 0, SectionMode.Db1, null, _textEncoding);

    /// <summary>Decodes the table sections into a connected, read-only object model of parts, assemblies, bolts, welds and attributes.</summary>
    /// <returns>A new <see cref="TeklaModel"/> representing the decoded model object graph.</returns>
    public TeklaModel ReadModel() => ModelBuilder.Build(this);

    /// <summary>Reads saved project information from the supported table 34 layouts.</summary>
    /// <returns>The project information, or null when the active row is missing or ambiguous.</returns>
    /// <exception cref="InvalidDataException">The model tables or project text cannot be read.</exception>
    public Db1ProjectInfo? ReadProjectInfo() => HoldsOnlyTextSections()
        ? null
        : Db1ProjectInfoReader.Read(Payload.Span, ReadTables());

    /// <summary>Reads active base points from the supported table 130 layout.</summary>
    /// <returns>The saved base points in file order.</returns>
    /// <exception cref="InvalidDataException">The tables or base point data cannot be read.</exception>
    public IReadOnlyList<Db1BasePoint> ReadBasePoints() => HoldsOnlyTextSections()
        ? []
        : Db1BasePointReader.Read(Payload, ReadTables());

    /// <summary>Reads active saved planning tasks from the supported table 87 layout.</summary>
    /// <returns>The tasks in file order with their direct members and any resolved scenario.</returns>
    /// <exception cref="InvalidDataException">The model tables or task text cannot be read.</exception>
    public IReadOnlyList<Db1Task> ReadTasks() => HoldsOnlyTextSections()
        ? [] : Db1TaskReader.Read(Payload.Span, ReadTables());

    /// <summary>Reads active saved Task Manager scenarios, including scenarios without tasks.</summary>
    /// <returns>The scenarios in table 92 order with their directly linked active tasks.</returns>
    /// <exception cref="InvalidDataException">The model tables or scenario text cannot be read.</exception>
    public IReadOnlyList<Db1TaskScenario> ReadTaskScenarios() => HoldsOnlyTextSections()
        ? [] : Db1TaskScenarioReader.Read(Payload.Span, ReadTables());

    /// <summary>Reads active planning dependencies from the supported table 88 layout.</summary>
    /// <returns>The dependencies in file order, with the stored task IDs even when an endpoint is unresolved.</returns>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IReadOnlyList<Db1TaskDependency> ReadTaskDependencies() => HoldsOnlyTextSections()
        ? [] : Db1TaskDependencyReader.Read(ReadTables());

    /// <summary>Reads active work type objects from the supported table 90 layout.</summary>
    /// <returns>The work type objects in file order.</returns>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IReadOnlyList<Db1TaskWorkType> ReadTaskWorkTypes() => HoldsOnlyTextSections()
        ? [] : Db1TaskWorkTypeReader.Read(Payload.Span, ReadTables());

    /// <summary>Reads active external model references from the supported table 55 layout.</summary>
    /// <returns>The references in file order, including entries with unresolved object or placement links.</returns>
    /// <exception cref="InvalidDataException">The tables or reference model data cannot be read.</exception>
    public IReadOnlyList<Db1ReferenceModel> ReadReferenceModels() => HoldsOnlyTextSections()
        ? []
        : Db1ReferenceModelReader.Read(ReadTables());

    /// <summary>Reads saved reference object identities from tables 1 and 75 and resolves their owners through table 16.</summary>
    /// <returns>The identities in table 75 order.</returns>
    /// <exception cref="InvalidDataException">The tables or a stored IFC GlobalId cannot be read.</exception>
    public IReadOnlyList<Db1ReferenceModelObjectIdentity> ReadReferenceModelObjectIdentities() =>
        HoldsOnlyTextSections() ? [] : Db1ReferenceModelReader.ReadObjectIdentities(ReadTables());

    /// <summary>Reads saved revisions from the lists of the active external model references.</summary>
    /// <returns>The revisions in reference model and stored list order.</returns>
    /// <exception cref="InvalidDataException">A revision or its list cannot be read or resolved uniquely.</exception>
    public IEnumerable<Db1ReferenceModelRevision> ReadReferenceModelRevisions() =>
        HoldsOnlyTextSections() ? [] : Db1ReferenceModelReader.ReadRevisions(Payload, ReadTables());

    /// <summary>Reads active attribute references from tables 38 and 39 and resolves their names.</summary>
    /// <param name="schema">An optional schema from the model's environment database, used as an additional source of names.</param>
    /// <returns>The references in file order, including those without a resolved name or value row.</returns>
    /// <exception cref="InvalidDataException">The model tables or an attribute name cannot be read.</exception>
    public IEnumerable<Db1AttributeReference> ReadAttributeReferences(DbvAttributeSchema? schema = null) =>
        HoldsOnlyTextSections() ? [] : Db1AttributeReferenceReader.Read(Payload, ReadTables(), schema);

    /// <summary>Reads stored object numbering associations from table 105, including superseded rows.</summary>
    /// <returns>The associations in file order with the source identity and active numbering entry when each resolves uniquely.</returns>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IEnumerable<Db1NumberingReference> ReadNumberingReferences() =>
        HoldsOnlyTextSections() ? [] : Db1NumberingReferenceReader.Read(ReadTables());

    /// <summary>Matches history actions to stored object rows in this model snapshot by GUID and optional type code.</summary>
    /// <param name="history">The history of the corresponding model.</param>
    /// <returns>One entry per action in history order, including entries with no matching row.</returns>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IEnumerable<HistoryObjectReference> ReadHistoryObjectReferences(HistoryChanges history)
    {
        ArgumentNullException.ThrowIfNull(history);
        return history.ObjectActions.Count == 0
            ? []
            : HistoryObjectLinker.Read(HoldsOnlyTextSections() ? [] : ReadTables(), history.ObjectActions);
    }

    /// <summary>Reads saved table 132 modification events, including superseded rows.</summary>
    /// <returns>The events in file order with their supported object and dependency references.</returns>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IEnumerable<Db1ModificationEvent> ReadModificationEvents() =>
        HoldsOnlyTextSections() ? [] : Db1ModificationEventReader.Read(ReadTables());

    /// <summary>Reads saved phase definitions from the supported unkeyed section layout.</summary>
    /// <returns>The definitions in file order, including superseded rows.</returns>
    /// <exception cref="InvalidDataException">The model tables or phase text cannot be read.</exception>
    public IEnumerable<Db1PhaseDefinition> ReadPhaseDefinitions() => HoldsOnlyTextSections()
        ? []
        : Db1PhaseDefinitionReader.Read(Payload, ReadTables());

    /// <summary>Reads the saved bolt hole snapshots from the 32-byte layout of table 10000212.</summary>
    /// <returns>The snapshots in file order, including superseded rows and identifiers without active model objects.</returns>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IEnumerable<Db1BoltHoleSnapshot> ReadBoltHoleSnapshots() => HoldsOnlyTextSections()
        ? []
        : ReadTables().Where(section => section.Key == BoltHoleSnapshotRow.TableKey &&
                section.RowSize == BoltHoleSnapshotRow.ExpectedRowSize)
            .SelectMany(section => section.Rows).Select(row => new Db1BoltHoleSnapshot(row, row.AsBoltHoleSnapshot()));

    /// <summary>Reads active owner records from the 164- and 180-byte layouts of table 62.</summary>
    /// <returns>The supported owner records in file order, or an empty list when there are none.</returns>
    /// <remarks>The text fields may contain personal information.</remarks>
    /// <exception cref="InvalidDataException">The model tables or an owner text field cannot be read.</exception>
    public IReadOnlyList<Db1OwnerRecord> ReadOwnerRecords() => HoldsOnlyTextSections()
        ? []
        : Db1OwnerRecordReader.Read(Payload.Span, ReadTables());

    /// <summary>Matches stored numeric attributes to option list entries in the model's environment schema.</summary>
    /// <param name="schema">The user-defined attribute schema from the corresponding environment database.</param>
    /// <returns>Unambiguous matches in active attribute association order.</returns>
    /// <exception cref="InvalidDataException">The model tables or a numeric attribute value cannot be read.</exception>
    public IReadOnlyList<Db1AttributeChoice> ReadAttributeChoices(DbvAttributeSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return schema.Choices.Count == 0 || HoldsOnlyTextSections()
            ? []
            : Db1AttributeChoiceReader.Read(ReadTables(), schema);
    }

    /// <summary>Reads save-stamp dates and times from active chains in table 50, in head-row order.</summary>
    /// <returns>The metadata of each save stamp, or an empty list when the model has no string pool.</returns>
    /// <exception cref="InvalidDataException">The tables are malformed, active pool IDs are ambiguous, or a save-stamp
    /// chain has a missing or cyclic link.</exception>
    public IReadOnlyList<PoolSaveStamp> ReadPoolSaveStamps() => HoldsOnlyTextSections()
        ? []
        : new StringPoolReader(ReadTables()).ReadSaveStamps();

    /// <summary>Reads the drawing table (the section with key 27 and rows of 256 bytes) and decodes its rows, leaving
    /// out the deleted and superseded ones; <see cref="TableSection.AsDrawings"/> decodes every row of the section.
    /// Builds a new list on each call.</summary>
    /// <returns>The drawings in file order; an empty list when the file has no drawing table. A file whose section
    /// separators all open text sections has no table-section area; that is an empty list too.</returns>
    /// <exception cref="InvalidDataException">The tables cannot be read, as <see cref="ReadTables"/>, the drawing table
    /// has rows of another size, or a text value of a drawing does not decode.</exception>
    public IReadOnlyList<DrawingRow> ReadDrawings() => HoldsOnlyTextSections()
        ? []
        : Db1DrawingTableReader.Read(ReadTables());

    /// <summary>Reads active saved model view rows from table 251 in file order.</summary>
    /// <returns>The model view records, including rows with no saved name.</returns>
    /// <exception cref="InvalidDataException">The tables are malformed or an active view row cannot be decoded.</exception>
    public IReadOnlyList<ModelViewRow> ReadModelViews() => HoldsOnlyTextSections()
        ? []
        : ReadTables().Where(table => table.Key == ModelViewRow.TableKey).SelectMany(table => table.Rows)
            .Where(row => row.IsActive).Select(ModelViewRow.Decode).ToArray();

    /// <summary>Reads active grid plane labels from table 139, in file order.</summary>
    /// <returns>The active labels, or an empty list when the file has no label rows.</returns>
    /// <exception cref="InvalidDataException">The tables are malformed, the label table has rows of an unexpected size,
    /// or a label cannot be decoded.</exception>
    public IReadOnlyList<GridPlaneLabelRow> ReadGridPlaneLabels() =>
        ReadActiveRows(GridPlaneLabelRow.TableKey, GridPlaneLabelRow.ExpectedRowSize, "grid plane label", row => row.AsGridPlaneLabel());

    /// <summary>Reads active model plane records from table 138, in file order.</summary>
    /// <returns>The active plane records, including planes with no grid label, or an empty list.</returns>
    /// <exception cref="InvalidDataException">The tables are malformed, the plane table has rows of an unexpected size,
    /// or a plane name or length cannot be decoded.</exception>
    public IReadOnlyList<ModelPlaneRow> ReadModelPlanes() =>
        ReadActiveRows(ModelPlaneRow.TableKey, ModelPlaneRow.ExpectedRowSize, "model plane", row => row.AsModelPlane());

    /// <summary>Reads active rectangular grid definitions from table 14, in file order.</summary>
    /// <returns>The active grid definitions, or an empty list when the file has no grid rows.</returns>
    /// <exception cref="InvalidDataException">The tables are malformed, the grid table has rows of an unexpected size,
    /// a text value cannot be decoded, or a grid extension is nonfinite.</exception>
    public IReadOnlyList<GridDefinitionRow> ReadGridDefinitions() =>
        ReadActiveRows(GridDefinitionRow.TableKey, GridDefinitionRow.ExpectedRowSize, "grid definition", row => row.AsGridDefinition());

    /// <summary>Reads rectangular grid definitions with their saved placement and member planes.</summary>
    /// <returns>Rectangular grids in active definition table order.</returns>
    /// <exception cref="InvalidDataException">The table data, a grid definition or a plane cannot be decoded.</exception>
    public IReadOnlyList<RectangularGridGeometry> ReadRectangularGridGeometry() => HoldsOnlyTextSections()
        ? []
        : GridPlaneGeometryReader.ReadRectangularGrids(ReadTables());

    /// <summary>Reads the saved geometry of model grid planes with active rows in table 139.</summary>
    /// <returns>The grid planes in label table order, with their coordinate systems from tables 3 and 47.</returns>
    /// <exception cref="InvalidDataException">A table is malformed, a label or coordinate cannot be decoded,
    /// or the coordinate system of a grid plane is missing or ambiguous.</exception>
    public IReadOnlyList<GridPlaneGeometry> ReadGridPlaneGeometry() => HoldsOnlyTextSections()
        ? []
        : GridPlaneGeometryReader.Read(ReadTables());

    private IReadOnlyList<T> ReadActiveRows<T>(int key, int expectedSize, string name, Func<TableRow, T> decode)
    {
        if (HoldsOnlyTextSections()) return [];

        return TableRowIndex.ReadActiveRows(ReadTables(), key, expectedSize, name).Select(decode).ToList();
    }
}
