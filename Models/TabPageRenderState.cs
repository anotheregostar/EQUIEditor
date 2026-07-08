using System.Collections.Generic;
using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class TabPageRenderState
{
    public XElement Container { get; init; } = null!;
    public string ActivePageName { get; init; } = string.Empty;
    public List<string> PageNames { get; init; } = new();
    public List<RenderWarning> Warnings { get; init; } = new();
}
