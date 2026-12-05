namespace TdbIO;

/// <summary>A stored option in a DBV@ model or drawing options file.</summary>
/// <param name="Row">The original section row, including its body and trailing TimeIds.</param>
/// <param name="Name">The stored ASCII option name.</param>
/// <param name="Field0">The raw unsigned 32-bit word at offset 0 of the row body.</param>
public abstract record DbvOption(TableRow Row, string Name, uint Field0);

/// <summary>A DBV@ option with both values, in their stored order.</summary>
/// <typeparam name="T">The stored value type: bool, int, double or string.</typeparam>
/// <param name="Row">The original section row, including its body and trailing TimeIds.</param>
/// <param name="Name">The stored ASCII option name.</param>
/// <param name="Field0">The raw unsigned 32-bit word at offset 0 of the row body.</param>
/// <param name="FirstValue">The first stored value.</param>
/// <param name="SecondValue">The second stored value.</param>
public sealed record DbvOption<T>(TableRow Row, string Name, uint Field0, T FirstValue, T SecondValue)
    : DbvOption(Row, Name, Field0);
