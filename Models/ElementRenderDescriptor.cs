using System.Collections.Generic;
using System.Windows;
using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class ElementRenderDescriptor
{
    public XElement Element { get; init; } = null!;
    public string ElementType { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public Rect Bounds { get; init; }
    public string? EffectiveTemplateName { get; init; }
    public string? EffectiveTemplateStatus { get; init; }
    public string? EffectiveTemplateSource { get; init; }
    public string? EffectiveTextureFile { get; init; }
    public List<RenderWarning> Warnings { get; init; } = new();
}
