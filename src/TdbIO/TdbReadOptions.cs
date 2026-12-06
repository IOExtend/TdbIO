using System.Collections.Frozen;
using System.Text;

namespace TdbIO;

/// <summary>Options for <see cref="TdbFile.Open(string, TdbReadOptions?)"/>.</summary>
public sealed class TdbReadOptions
{
    private const long DefaultMaxUnpackedLength = 1L << 30;

    private readonly long _maxUnpackedLength = DefaultMaxUnpackedLength;
    private readonly IReadOnlySet<string> roundBarProfileAliases = FrozenSet<string>.Empty;

    /// <summary>Exact additional prefixes for solid round bars, when the model's environment defines them.
    /// Each alias uses the same single diameter in millimetres as the built-in <c>D</c> profile.</summary>
    public IReadOnlySet<string> RoundBarProfileAliases
    {
        get => roundBarProfileAliases;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("A round bar profile alias must have a nonempty prefix.", nameof(value));
            roundBarProfileAliases = value.ToFrozenSet(StringComparer.Ordinal);
        }
    }

    /// <summary>A new instance with the default values.</summary>
    public static TdbReadOptions Default => new();

    /// <summary>The largest number of bytes read into memory: the unpacked size of gzip data, or the size of an
    /// uncompressed file. Larger input is rejected with <see cref="InvalidDataException"/> instead of being cut. The default
    /// is 1 GiB; the valid range is 1 to <see cref="Array.MaxLength"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is out of range.</exception>
    public long MaxUnpackedLength
    {
        get => _maxUnpackedLength;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, (long)Array.MaxLength);
            _maxUnpackedLength = value;
        }
    }

    /// <summary>The encoding of templates and reports (<c>.tpl</c>, <c>.rpt</c>, <c>.xsr</c>) and of the text values in
    /// the table rows of model databases and DBV@ files (<see cref="TableRow.TextEncoding"/>), used as given. When null
    /// (the default) the encoding is chosen from the bytes: for a template or report UTF-8 after a byte order mark, ASCII,
    /// UTF-8, then code page 1251 or 1252; for each text value of a row ASCII or UTF-8 when its bytes are, else code page
    /// 1251 or 1252 chosen once for a model database from all such values (for each value in a DBV@ file, whose sections
    /// have no table key). The text of a model is single-byte in the code page of the system that saved it, and nothing
    /// in the file names that page. The choice between the two pages counts bytes from 0xC0, which hold Cyrillic letters
    /// in 1251 and Latin letters with diacritics in 1252: give the encoding for a model saved with a Western European
    /// page. Drawing property values and drawing layout names use this encoding when given and strict ASCII by default.
    /// Snapshot titles use this encoding when given, or choose it from the title bytes. Object groups and object representations
    /// use the same encoding rules as templates and reports.</summary>
    public Encoding? TextEncoding { get; init; }
}
