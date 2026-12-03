namespace TdbIO;

/// <summary>A stored numeric model attribute matched to an option list entry in the environment database.</summary>
/// <param name="Row">The original numeric attribute association row.</param>
/// <param name="Assignment">The table 38 association, including the model object identifier.</param>
/// <param name="Value">The linked table 48 numeric value, including its stored name and code.</param>
/// <param name="Definition">The environment definition with the same name.</param>
/// <param name="Choice">The environment choice with the same stored value code.</param>
public readonly record struct Db1AttributeChoice(TableRow Row, NumAttrRow Assignment, NumAttrAttrRow Value,
    DbvAttributeDefinition Definition, DbvAttributeChoice Choice);
