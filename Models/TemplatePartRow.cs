using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class TemplatePartRow
{
    public int Index { get; init; }
    public string Template { get; init; } = string.Empty;
    public string Field { get; init; } = string.Empty;
    public string Reference { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string XmlSource { get; init; } = string.Empty;
    public string TextureFile { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    public XElement? Element { get; init; }
}
