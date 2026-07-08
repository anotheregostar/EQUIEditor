using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class TextureTemplateRow
{
    public int Index { get; init; }
    public string Kind { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string SourceElement { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string Details { get; init; } = string.Empty;
    public XElement? Element { get; init; }
}
