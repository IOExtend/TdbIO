using System.Xml;
using System.Xml.Linq;

namespace TdbIO.Internal;

internal static class TaskManagerXml
{
    internal static XElement ReadRoot(Stream stream, string rootName, string catalogName)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = TdbFile.TextMaxLength,
        });
        XDocument document;
        try
        {
            document = XDocument.Load(reader);
        }
        catch (XmlException error)
        {
            throw new InvalidDataException($"Invalid task manager {catalogName} XML.", error);
        }

        if (document.Root is not { } root || root.Name != rootName)
            throw new InvalidDataException($"Expected a {rootName} root.");
        return root;
    }
}
