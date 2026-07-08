namespace EQUILayoutStudio.Models;

public sealed class RecentFileRow
{
    public int Index { get; set; }
    public string FileName { get; set; } = "";
    public string Folder { get; set; } = "";
    public string FullPath { get; set; } = "";
    public string Status { get; set; } = "";
}
