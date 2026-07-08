using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class EqXmlNodeInfo
{
    public required XElement Element { get; init; }
    public required string DisplayName { get; init; }
    public required string ElementType { get; init; }
    public string? ItemName { get; init; }
    public int? LineNumber { get; init; }

    public override string ToString() => DisplayName;
}
