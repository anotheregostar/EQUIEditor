using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class SelectionRow
{
    public string Name { get; set; } = "";
    public string ElementType { get; set; } = "";
    public XElement? Element { get; set; }
}
