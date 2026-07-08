namespace EQUILayoutStudio.Models;

public sealed class RenderWarning
{
    public string Severity { get; init; } = "Warning";
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}
