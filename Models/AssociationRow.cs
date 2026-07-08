using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class AssociationRow
{
    public int Index { get; set; }
    public string Relationship { get; set; } = "";
    public string Name { get; set; } = "";
    public string ElementType { get; set; } = "";
    public string ScreenID { get; set; } = "";
    public string Status { get; set; } = "";
    public XElement? Element { get; set; }
}
