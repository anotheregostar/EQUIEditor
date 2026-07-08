using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class ValidationIssue
{
    public string Severity { get; set; } = "Info";
    public string Message { get; set; } = "";
    public string ElementType { get; set; } = "";
    public string ElementName { get; set; } = "";
    public int? LineNumber { get; set; }
    public XElement? Element { get; set; }
}
