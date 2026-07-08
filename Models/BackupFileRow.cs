namespace EQUILayoutStudio.Models;

public sealed class BackupFileRow
{
    public int Index { get; set; }
    public string FileName { get; set; } = "";
    public string Folder { get; set; } = "";
    public string FullPath { get; set; } = "";
    public string Modified { get; set; } = "";
    public long SizeBytes { get; set; }
}
