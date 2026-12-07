namespace TdbIO;

/// <summary>Reads saved per-user visibility settings for external model references.</summary>
public static class ReferenceModelVisibility
{
    /// <summary>Reads the visible reference object GUIDs from the REFE records in an <c>xs_user.*</c> file.
    /// GUIDs correspond to <see cref="Db1ReferenceModel.ObjectGuid"/>.</summary>
    /// <param name="userSettings">The contents of the user settings file chosen by the caller.</param>
    /// <returns>The visible GUIDs, or an empty set when the file has no visible records.</returns>
    /// <exception cref="InvalidDataException">A REFE record is malformed or a GUID is repeated.</exception>
    public static IReadOnlySet<Guid> ReadVisibleGuids(ReadOnlySpan<byte> userSettings)
        => XsUserSettings.ReadVisibleReferenceGuids(userSettings);
}
