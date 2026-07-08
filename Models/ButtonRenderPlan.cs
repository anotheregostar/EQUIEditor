using System.Collections.Generic;
using System.Windows.Media;
using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class ButtonRenderPlan
{
    public XElement ButtonElement { get; init; } = null!;
    public string State { get; init; } = "Normal";
    public RenderTexturePart? Background { get; init; }
    public RenderTexturePart? Decal { get; init; }
    public string? Text { get; init; }
    public Brush? TextBrush { get; init; }
    public bool UsedFallbackState { get; init; }
    public List<RenderWarning> Warnings { get; init; } = new();
}
