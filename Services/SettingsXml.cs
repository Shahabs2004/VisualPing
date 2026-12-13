using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using VisualPing.Models;

namespace VisualPing.Services;

public static class SettingsXml
{
    public const int MaximumSettingsFileBytes = 1_000_000;

    public static string Serialize(PingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var serializer = new XmlSerializer(typeof(PingSettings));
        using var writer = new StringWriter();
        serializer.Serialize(writer, settings);
        return writer.ToString();
    }

    public static PingSettings Deserialize(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);

        if (Encoding.UTF8.GetByteCount(xml) > MaximumSettingsFileBytes)
            throw new InvalidDataException("The settings file is too large.");

        using var reader = new StringReader(xml);
        using var xmlReader = XmlReader.Create(reader, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        });

        var serializer = new XmlSerializer(typeof(PingSettings));
        return serializer.Deserialize(xmlReader) as PingSettings
            ?? throw new InvalidDataException("The settings file is empty or invalid.");
    }
}
