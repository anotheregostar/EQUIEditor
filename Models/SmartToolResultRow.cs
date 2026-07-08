using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class SmartToolResultRow
{
    public string Kind { get; init; } = string.Empty;
    public string Element { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public XElement? XmlElement { get; init; }
}
