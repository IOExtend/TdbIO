using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace TdbIO.Internal;

internal sealed class ShapeXml(byte[] payload)
{
    internal XElement ReadRoot(string name)
    {
        if (payload.Length > TdbFile.TextMaxLength)
            throw FormatError.At("shape XML exceeds the 16 MiB text limit", TdbFile.TextMaxLength);

        using var stream = new MemoryStream(payload, writable: false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = TdbFile.TextMaxLength,
        });
        try
        {
            var root = XElement.Load(reader, LoadOptions.SetLineInfo);
            if (root.Name != name)
                throw Error(root, $"expected {name} root");
            // Read the end of the document as well, so trailing content is checked.
            while (reader.Read()) { }
            return root;
        }
        catch (XmlException error)
        {
            throw Error(error.LineNumber, "invalid shape XML");
        }
    }

    internal XElement Required(XElement parent, string name) =>
        Optional(parent, name) ?? throw Error(parent, $"missing {name} element");

    internal XElement? Optional(XElement parent, string name)
    {
        using var children = parent.Elements(name).GetEnumerator();
        if (!children.MoveNext())
            return null;
        XElement element = children.Current;
        if (children.MoveNext())
            throw Error(children.Current, $"repeated {name} element");
        return element;
    }

    internal IEnumerable<XElement> Children(XElement parent, string name)
    {
        foreach (var child in parent.Elements())
        {
            if (child.Name != name)
                throw Error(child, $"expected {name} element");
            yield return child;
        }
    }

    internal string Text(XElement parent, string name) => Scalar(Required(parent, name));

    internal int Integer(XElement element) =>
        int.TryParse(Scalar(element), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : throw Error(element, "expected an integer");

    internal Guid Identifier(XObject node, string text) =>
        Guid.TryParseExact(text.Trim(), "D", out var value)
            ? value
            : throw Error(node, "expected a GUID");

    internal ModelVector3D Point(XElement element) =>
        new(Coordinate(Required(element, "X")), Coordinate(Required(element, "Y")), Coordinate(Required(element, "Z")));

    internal bool Boolean(XElement element) =>
        bool.TryParse(Scalar(element), out bool value) ? value : throw Error(element, "expected a Boolean");

    internal ModelVector3D VectorAttributes(XElement element, bool omitZeroComponents) =>
        new(CoordinateAttribute(element, "X", omitZeroComponents),
            CoordinateAttribute(element, "Y", omitZeroComponents),
            CoordinateAttribute(element, "Z", omitZeroComponents));

    private double CoordinateAttribute(XElement element, string name, bool omitZeroComponents) =>
        element.Attribute(name) is { } attribute
            ? Coordinate(attribute, attribute.Value)
            : omitZeroComponents ? 0 : throw Error(element, $"missing {name} attribute");

    private double Coordinate(XElement element) => Coordinate(element, Scalar(element));

    private double Coordinate(XObject node, string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
        double.IsFinite(value)
            ? value
            : throw Error(node, "expected a finite coordinate");

    private string Scalar(XElement element) =>
        !element.HasElements ? element.Value : throw Error(element, "expected a text value");

    internal InvalidDataException Error(XObject node, string message) => Error(((IXmlLineInfo)node).LineNumber, message);

    private InvalidDataException Error(int line, string message)
    {
        // Report the byte offset of the line in the unpacked UTF-8 XML.
        int offset = 0;
        for (int row = 1; row < line && offset < payload.Length;)
        {
            byte b = payload[offset++];
            if (b == '\r' && offset < payload.Length && payload[offset] == '\n') offset++;
            if (b is (byte)'\r' or (byte)'\n') row++;
        }
        return FormatError.At(message, offset, Math.Max(1, line));
    }
}
