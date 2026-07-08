using System.Xml.Linq;

namespace EQUILayoutStudio.Models;

public sealed class EqVisualElement
{
    public required XElement Element { get; init; }
    public required string ElementType { get; init; }
    public required string DisplayName { get; init; }
    public string? ItemName { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public string? Text { get; init; }
    public string? EqType { get; init; }
    public bool IsPreviewRoot { get; init; }
    public bool IsLayoutControlled { get; init; }
    public bool IsHiddenByContainer { get; init; }
    public double Opacity { get; init; } = 1.0;
    public string? ParentContainerName { get; init; }
    public string? LayerHint { get; init; }
    public string? Notes { get; init; }
    public int HierarchyDepth { get; init; }
    public int DrawOrder { get; init; }
}
