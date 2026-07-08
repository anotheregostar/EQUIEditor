using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class ResourceDiagnosticRow
{
    public int Index { get; init; }
    public string Category { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
    public string Details { get; init; } = string.Empty;
    public XElement? Element { get; init; }
}
