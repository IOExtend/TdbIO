using System.Globalization;
using System.Text;

namespace TdbIO.Internal;

internal static class TaskCalendarReader
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal static TaskCalendar Read(Stream stream)
    {
        ReadOnlySpan<byte> bytes = InputReader.ReadAll(stream, TdbFile.TextMaxLength, [], "text length limit");
        if (bytes.StartsWith(Utf8Preamble))
            bytes = bytes[Utf8Preamble.Length..];

        string text;
        try
        {
            text = Utf8.GetString(bytes);
        }
        catch (DecoderFallbackException error)
        {
            throw new InvalidDataException("Invalid UTF-8 in the task calendar.", error);
        }

        using var source = new StringReader(text);
        int number = 0;
        if (NextLine(source, ref number) != "BEGIN:VCALENDAR")
            throw Invalid("expected BEGIN:VCALENDAR", number);

        string version = NextLine(source, ref number) switch
        {
            "VERSION:2.0" => "2.0",
            "VERSION:3.0" => "3.0",
            _ => throw Invalid("expected calendar version 2.0 or 3.0", number),
        };
        var kind = version == "2.0" ? DateTimeKind.Utc : DateTimeKind.Unspecified;
        var events = new List<TaskCalendarEvent>();
        string? lastLine;
        while ((lastLine = NextLine(source, ref number)) == "BEGIN:VEVENT")
            events.Add(ReadEvent(source, kind, ref number));

        if (lastLine != "END:VCALENDAR")
            throw Invalid("expected BEGIN:VEVENT or END:VCALENDAR", number);
        if (NextLine(source, ref number) is not null)
            throw Invalid("unexpected content after END:VCALENDAR", number);
        return new TaskCalendar(version, events);
    }

    private static ReadOnlySpan<byte> Utf8Preamble => [0xEF, 0xBB, 0xBF];

    private static TaskCalendarEvent ReadEvent(StringReader source, DateTimeKind kind, ref int number)
    {
        var fields = new Dictionary<string, (string Value, int Line)>(StringComparer.Ordinal);
        while (NextLine(source, ref number) is { } line)
        {
            if (line == "END:VEVENT")
            {
                var start = fields.GetValueOrDefault("DTSTART", (null!, number));
                var end = fields.GetValueOrDefault("DTEND", (null!, number));
                var startDate = Date(start.Value, kind, "DTSTART", start.Line);
                var endDate = Date(end.Value, kind, "DTEND", end.Line);
                if (endDate < startDate) throw Invalid("DTEND precedes DTSTART", end.Line);
                return new TaskCalendarEvent(startDate, endDate, fields.GetValueOrDefault("SUMMARY").Value,
                    Flag(fields, "ISWORKINGDAY"), Flag(fields, "ISDAYOFWEEKSCHEDULE"),
                    fields.TryGetValue("RRULE", out var rule) ? ReadRecurrence(rule.Value, kind, rule.Line) : null);
            }

            int separator = line.AsSpan().IndexOfAny(':', '=');
            if (separator <= 0 || line.StartsWith("BEGIN:", StringComparison.Ordinal) ||
                line.StartsWith("END:", StringComparison.Ordinal))
                throw Invalid("expected an event property or END:VEVENT", number);

            string key = line[..separator];
            char expected = key switch
            {
                "DTSTART" or "DTEND" or "SUMMARY" or "RRULE" => ':',
                "ISWORKINGDAY" or "ISDAYOFWEEKSCHEDULE" => '=',
                _ => '\0',
            };
            if (expected == '\0') continue;
            if (line[separator] != expected) throw Invalid($"invalid separator for {key}", number);
            if (!fields.TryAdd(key, (line[(separator + 1)..], number)))
                throw Invalid($"repeated event property {key}", number);
        }
        throw Invalid("expected END:VEVENT", number);
    }

    private static TaskCalendarRecurrence ReadRecurrence(string rule, DateTimeKind kind, int number)
    {
        var terms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string part in rule.Split(';'))
        {
            int separator = part.IndexOf('=');
            if (separator <= 0 || !terms.TryAdd(part[..separator], part[(separator + 1)..]))
                throw Invalid("malformed or repeated recurrence term", number);
        }

        var frequency = terms.GetValueOrDefault("FREQ") switch
        {
            "WEEKLY" => TaskCalendarFrequency.Weekly,
            "YEARLY" => TaskCalendarFrequency.Yearly,
            _ => throw Invalid("unsupported recurrence frequency", number),
        };
        if (terms.Keys.Any(key => key is not ("FREQ" or "INTERVAL" or "COUNT" or "UNTIL")))
            throw Invalid("unsupported recurrence term", number);

        int? interval = PositiveInteger(terms, "INTERVAL", number);
        int? count = PositiveInteger(terms, "COUNT", number);
        DateTime? until = terms.TryGetValue("UNTIL", out var limit) ? Date(limit, kind, "UNTIL", number) : null;
        if (count.HasValue && until.HasValue)
            throw Invalid("a recurrence specifies both COUNT and UNTIL", number);
        return new TaskCalendarRecurrence(frequency, interval, count, until);
    }

    private static int? PositiveInteger(Dictionary<string, string> terms, string key, int number)
    {
        if (!terms.TryGetValue(key, out var value)) return null;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int result) || result <= 0)
            throw Invalid($"invalid recurrence {key}", number);
        return result;
    }

    private static bool Flag(Dictionary<string, (string Value, int Line)> fields, string key)
    {
        if (!fields.TryGetValue(key, out var field)) return false;
        if (!bool.TryParse(field.Value, out bool result))
            throw Invalid($"invalid event property {key}", field.Line);
        return result;
    }

    private static DateTime Date(string? value, DateTimeKind kind, string field, int number)
    {
        if (kind == DateTimeKind.Utc && value is not null && value.EndsWith('Z'))
            value = value[..^1];
        if (!DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var result))
            throw Invalid($"invalid or missing {field}", number);
        return DateTime.SpecifyKind(result, kind);
    }

    private static string? NextLine(StringReader source, ref int number)
    {
        while (source.ReadLine() is { } line)
        {
            number++;
            if (!string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                return line;
        }
        return null;
    }

    private static InvalidDataException Invalid(string message, int line) =>
        new(string.Create(CultureInfo.InvariantCulture, $"Invalid task calendar at line {Math.Max(1, line)}: {message}."));
}
