using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public class CommentedElementRow
{
    public int Index { get; set; }
    public string ElementName { get; set; } = string.Empty;
    public string ElementType { get; set; } = string.Empty;
    public string ScreenID { get; set; } = string.Empty;
    public string OriginalParent { get; set; } = string.Empty;
    public int? LineNumber { get; set; }
    public string Preview { get; set; } = string.Empty;
    public XComment Comment { get; set; } = null!;
}
