using System.Windows.Media;
using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class RenderTexturePart
{
    public string Reference { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string SourceDescription { get; init; } = string.Empty;
    public string? TexturePath { get; init; }
    public ImageSource? Image { get; init; }
    public XElement? SourceElement { get; init; }
}
