namespace TdbIO;

/// <summary>The project information saved in a model database.</summary>
/// <param name="Row">The original table 34 row, with its marker and transaction bounds.</param>
/// <param name="Id">The record identifier saved in table 34.</param>
/// <param name="ProjectNumber">The saved project number.</param>
/// <param name="Name">The project name.</param>
/// <param name="Builder">The builder name.</param>
/// <param name="Location">The location text.</param>
/// <param name="Address">The project address.</param>
/// <param name="PostalBox">The postal box.</param>
/// <param name="Town">The town.</param>
/// <param name="Region">The region.</param>
/// <param name="PostalCode">The postal code.</param>
/// <param name="Country">The country.</param>
/// <param name="Designer">The designer name.</param>
/// <param name="StartDate">The saved start date text.</param>
/// <param name="EndDate">The saved end date text.</param>
/// <param name="Object">The object information.</param>
/// <param name="Info1">The first additional information field.</param>
/// <param name="Info2">The second additional information field.</param>
/// <param name="Description">The description from the active project attribute, when it resolves uniquely.</param>
public sealed record Db1ProjectInfo(TableRow Row, int Id, string ProjectNumber, string Name, string Builder,
    string Location, string Address, string PostalBox, string Town, string Region, string PostalCode, string Country,
    string Designer, string StartDate, string EndDate, string Object, string Info1, string Info2, string? Description)
{
    /// <summary>The GUID of the project base point saved in the supported table 34 layout, when present.</summary>
    public Guid? ProjectBasePointGuid { get; internal init; }
}
