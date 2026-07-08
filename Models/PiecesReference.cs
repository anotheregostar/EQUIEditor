using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class PiecesReference
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public string Status { get; set; } = "";
    public string ElementType { get; set; } = "";
    public int? LineNumber { get; set; }
    public XElement? PieceElement { get; set; }
    public XElement? ReferencedElement { get; set; }
}
