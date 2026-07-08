using System.Collections.Generic;

namespace EQUILayoutStudio.Models;

public sealed class PropertyRow
{
    public required string Property { get; init; }
    public string? Value { get; set; }
    public bool IsEditable { get; init; } = true;
    public IReadOnlyList<string> Options { get; init; } = new List<string>();
}
