using System.Collections.Generic;
using System.Windows.Media;
using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class InvSlotRenderPlan
{
    public XElement Element { get; init; } = null!;
    public RenderTexturePart? Background { get; init; }
    public RenderTexturePart? Frame { get; init; }
    public RenderTexturePart? Decal { get; init; }
    public Brush? BackgroundBrush { get; init; }
    public Brush? FrameBrush { get; init; }
    public List<RenderWarning> Warnings { get; init; } = new();
}
