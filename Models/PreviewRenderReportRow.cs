using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class PreviewRenderReportRow
{
    public int Index { get; init; }
    public string Element { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public string Bounds { get; init; } = string.Empty;
    public string Template { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public int WarningCount { get; init; }
    public string Warnings { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
    public XElement? XmlElement { get; init; }
}
