namespace TdbIO.Internal;

internal sealed class ComponentModelReader(IReadOnlyList<TableSection> sections)
{
    private readonly ILookup<int, TableRow> connections =
        TableRowIndex.Create(sections, ModelConnection.TableKey, ModelConnection.RowSize);
    private readonly ILookup<int, TableRow> macroComponents =
        TableRowIndex.Create(sections, ModelMacroComponent.TableKey, ModelMacroComponent.RowSize);

    internal ModelObject? Read(ObjectRow item, int phase, IReadOnlyDictionary<string, string>? text,
        IReadOnlyDictionary<string, double>? numbers, IReadOnlyDictionary<string, long>? numberOffsets)
    {
        if (item.Subtype != 0) return null;
        if (item.Type == ModelConnection.TypeCode && TableRowIndex.FindUnique(connections, item.Id) is { } connection &&
            Bytes.I32(connection.Body.Span, 4) == ModelConnection.TypeCode)
        {
            return new ModelConnection(item, phase, Bytes.I32(connection.Body.Span, 8), text, numbers)
            {
                NumericAttributeOffsets = numberOffsets,
            };
        }

        if (item.Type != ModelMacroComponent.TypeCode || TableRowIndex.FindUnique(macroComponents, item.Id) is not { } macro)
            return null;

        ReadOnlySpan<byte> body = macro.Body.Span;
        int code = Bytes.I32(body, 16);
        int field20 = Bytes.I32(body, 20);
        if (Bytes.I32(body, 4) != ModelMacroComponent.TypeCode || code <= 0 || field20 is not (896 or 897))
            return null;

        return new ModelMacroComponent(item, phase, code, field20, text, numbers)
        {
            NumericAttributeOffsets = numberOffsets,
        };
    }
}
