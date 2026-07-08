using System.Collections.Generic;
using System.Windows.Media;
using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class NineSliceRenderPlan
{
    public XElement Element { get; init; } = null!;
    public string? TemplateName { get; init; }
    public string Status { get; init; } = "Fallback";
    public Brush? CenterBrush { get; init; }
    public Brush? EdgeBrush { get; init; }
    public Brush? TitleBrush { get; init; }
    public int BorderSize { get; init; } = 2;
    public List<RenderWarning> Warnings { get; init; } = new();
}
