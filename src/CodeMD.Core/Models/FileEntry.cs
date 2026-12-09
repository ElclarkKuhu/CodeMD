namespace CodeMD.Core.Models;

public enum FileStatus
{
    Included,
    ExcludedByIgnore,
    ExcludedByFilter,
    ExcludedSecret,
    SkippedBinary,
    SkippedTooLarge,
    SkippedError
}

public sealed record FileEntry(
    string Path,
    string RelativePath,
    long SizeBytes,
    int EstimatedTokens,
    FileStatus Status,
    string? Reason = null,
    bool IsSecret = false,
    bool IsGitChanged = false,
    bool IsBinary = false,
    int? ExactTokens = null)
{
    public int DisplayTokens => ExactTokens ?? EstimatedTokens;
    public bool IsIncludedByDefault => Status == FileStatus.Included;
}

public sealed record ScanResult(
    IReadOnlyList<string> Roots,
    string RootName,
    IReadOnlyList<FileEntry> Files,
    bool UsedGitDiscovery)
{
    public long TotalIncludedBytes => Files.Where(f => f.Status == FileStatus.Included).Sum(f => f.SizeBytes);
    public int TotalIncludedTokens => Files.Where(f => f.Status == FileStatus.Included).Sum(f => f.DisplayTokens);
    public int IncludedCount => Files.Count(f => f.Status == FileStatus.Included);
}
