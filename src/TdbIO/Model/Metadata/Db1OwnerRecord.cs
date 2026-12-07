using System.Globalization;

namespace TdbIO;

/// <summary>An active owner record in table 62 of a model database.</summary>
/// <param name="Row">The original row, including its stored transaction identifiers.</param>
/// <param name="Id">The identifier referenced by nonzero owner IDs in model object, attribute and reference revision rows.</param>
/// <param name="Text4">The zero-terminated text in the 80-byte field at body offset 4.</param>
/// <param name="Text84">The zero-terminated text in the 80-byte field at body offset 84.</param>
/// <param name="Guid">The network-order GUID at body offset 164, or null for a 164-byte record.</param>
public readonly record struct Db1OwnerRecord(TableRow Row, int Id, string Text4, string Text84, Guid? Guid)
{
    /// <summary>Returns a short description with the owner identifier.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"Owner #{Id}");
}
