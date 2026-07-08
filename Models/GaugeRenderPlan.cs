using System.Collections.Generic;
using System.Windows.Media;
using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class GaugeRenderPlan
{
    public XElement GaugeElement { get; init; } = null!;
    public RenderTexturePart? Background { get; init; }
    public RenderTexturePart? Fill { get; init; }
    public RenderTexturePart? Lines { get; init; }
    public Brush? BackgroundBrush { get; init; }
    public Brush? FillBrush { get; init; }
    public List<RenderWarning> Warnings { get; init; } = new();
}
