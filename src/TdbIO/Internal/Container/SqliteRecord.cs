using System.Text;

namespace TdbIO.Internal;

/// <summary>Reads the serial types and values of a SQLite record in column order.</summary>
internal ref struct SqliteRecord
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly ReadOnlySpan<byte> _header;
    private readonly ReadOnlySpan<byte> _payload;
    private readonly int _offset;
    private int _typeCursor;
    private int _valueCursor;

    internal SqliteRecord(ReadOnlySpan<byte> payload, int offset)
    {
        _typeCursor = 0;
        ulong size = SqliteTableReader.ReadVarint(payload, ref _typeCursor, offset);
        if (size < (ulong)_typeCursor || size > (ulong)payload.Length)
            throw FormatError.At("invalid SQLite record header size", offset);
        _header = payload[..(int)size];
        _payload = payload;
        _valueCursor = (int)size;
        _offset = offset;
    }

    internal void Skip() => ReadField(out _);

    internal void RequireNull()
    {
        ReadField(out ulong type);
        if (type != 0) throw FormatError.At("expected a SQLite rowid alias", _offset);
    }

    internal long ReadRequiredInteger() =>
        ReadInteger() ?? throw FormatError.At("expected a non-null SQLite integer", _offset);

    internal long? ReadInteger()
    {
        ReadOnlySpan<byte> value = ReadField(out ulong type);
        if (type == 0) return null;
        if (type == 8) return 0;
        if (type == 9) return 1;
        if (type is < 1 or > 6)
            throw FormatError.At("expected a SQLite integer", _offset);

        long number = (sbyte)value[0];
        foreach (byte chunk in value[1..]) number = (number << 8) | chunk;
        return number;
    }

    internal Guid ReadRequiredGuid(bool bigEndian) =>
        ReadGuid(bigEndian) ?? throw FormatError.At("expected a non-null SQLite GUID", _offset);

    internal Guid? ReadGuid(bool bigEndian)
    {
        ReadOnlySpan<byte> value = ReadField(out ulong type);
        if (type == 0) return null;
        if (type != 44) throw FormatError.At("expected a SQLite 16-byte GUID", _offset);
        return new Guid(value, bigEndian);
    }

    internal string ReadText()
    {
        ReadOnlySpan<byte> value = ReadField(out ulong type);
        if (type < 13 || (type & 1) == 0) throw FormatError.At("expected SQLite text", _offset);
        try
        {
            return Utf8.GetString(value);
        }
        catch (DecoderFallbackException e)
        {
            throw FormatError.At("invalid SQLite UTF-8 text", _offset + _valueCursor - value.Length, e);
        }
    }

    internal void End()
    {
        if (_typeCursor != _header.Length || _valueCursor != _payload.Length)
            throw FormatError.At("unexpected values in SQLite record", _offset);
    }

    private ReadOnlySpan<byte> ReadField(out ulong type)
    {
        type = SqliteTableReader.ReadVarint(_header, ref _typeCursor, _offset);
        ulong size = type switch
        {
            0 or 8 or 9 => 0,
            <= 4 => type,
            5 => 6,
            6 or 7 => 8,
            10 or 11 => throw FormatError.At("reserved SQLite serial type", _offset),
            _ => (type - 12) / 2,
        };
        if (size > (ulong)(_payload.Length - _valueCursor))
            throw FormatError.At("incomplete SQLite field", _offset + _valueCursor);
        ReadOnlySpan<byte> value = _payload.Slice(_valueCursor, (int)size);
        _valueCursor += (int)size;
        return value;
    }
}
