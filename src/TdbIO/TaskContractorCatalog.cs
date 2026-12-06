using TdbIO.Internal;

namespace TdbIO;

/// <summary>The task manager contractors in a model's Contractors.xml file.</summary>
public sealed class TaskContractorCatalog
{
    private readonly Dictionary<string, TaskContractor> _byCode;

    private TaskContractorCatalog(List<TaskContractor> contractors, Dictionary<string, TaskContractor> byCode)
    {
        Contractors = contractors.AsReadOnly();
        _byCode = byCode;
    }

    /// <summary>The entries in file order, including entries with an empty name.</summary>
    public IReadOnlyList<TaskContractor> Contractors { get; }

    /// <summary>Looks up an exact code, such as <see cref="Db1Task.ContractorCode"/>.</summary>
    /// <returns>The contractor for the code, or null when absent.</returns>
    public TaskContractor? FindByCode(string? code) => code is null ? null : _byCode.GetValueOrDefault(code);

    /// <summary>Reads a Contractors.xml stream, leaving it open.</summary>
    /// <exception cref="InvalidDataException">The catalog is malformed or repeats a contractor code.</exception>
    public static TaskContractorCatalog Read(Stream stream)
    {
        var root = TaskManagerXml.ReadRoot(stream, "ContractorsList", "contractor");
        var contractors = new List<TaskContractor>();
        var byCode = new Dictionary<string, TaskContractor>(StringComparer.Ordinal);
        foreach (var element in root.Elements("Contractor"))
        {
            string? code = (string?)element.Attribute("id");
            string? name = (string?)element.Attribute("name");
            if (string.IsNullOrWhiteSpace(code) || name is null)
                throw new InvalidDataException("A contractor is missing its code or name.");

            var contractor = new TaskContractor(code, name);
            if (!byCode.TryAdd(code, contractor))
                throw new InvalidDataException("A contractor code is repeated.");
            contractors.Add(contractor);
        }

        return new TaskContractorCatalog(contractors, byCode);
    }
}

/// <summary>A task manager contractor.</summary>
/// <param name="Code">The saved contractor code.</param>
/// <param name="Name">The saved display name.</param>
public sealed record TaskContractor(string Code, string Name);
