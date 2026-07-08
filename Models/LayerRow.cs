using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class LayerRow
{
    public int Index { get; init; }
    public string Element { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public int X { get; init; }
    public int Y { get; init; }
    public int CX { get; init; }
    public int CY { get; init; }
    public int Z { get; init; }
    public double Opacity { get; init; }
    public string Layer { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    public XElement? XmlElement { get; init; }
}
