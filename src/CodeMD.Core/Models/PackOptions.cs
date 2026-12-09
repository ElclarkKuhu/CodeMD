namespace CodeMD.Core.Models;

public enum OutputFormat
{
    Markdown,
    Xml
}

public sealed class PackOptions
{
    public List<string> Paths { get; set; } = [];
    public OutputFormat Format { get; set; } = OutputFormat.Markdown;
    public string? Preset { get; set; }
    public List<string> Includes { get; set; } = [];
    public List<string> Excludes { get; set; } = [];
    public string? GitDiffRef { get; set; }
    public bool UseGitDiff { get; set; }
    public bool StagedOnly { get; set; }
    public bool TreeOnly { get; set; }
    public bool IncludeDirectoryTree { get; set; } = true;
    public bool ElevateReadme { get; set; } = true;
    public bool LineNumbers { get; set; }
    public long MaxFileSizeBytes { get; set; } = 1024 * 1024; // 1 MB
    public int MaxFileLines { get; set; } = 10_000;
    public bool AllowSecrets { get; set; }
    public bool ScanSecretContent { get; set; } = true;
    public bool UseGitIgnore { get; set; } = true;
    public bool UseCodeIgnore { get; set; } = true;
    public bool UseDefaultExcludes { get; set; } = true;
    public bool NormalizeLineEndings { get; set; } = true;
    public string? OutputPath { get; set; }
    public List<string> ExtraSecretPatterns { get; set; } = [];
    public HashSet<string>? ExplicitIncludedRelativePaths { get; set; }
}

public sealed record PackedFileSummary(
    string RelativePath,
    int Tokens,
    long SizeBytes,
    bool WasTruncated,
    string? SkipReason = null);

public sealed record PackResult(
    string RootName,
    OutputFormat Format,
    string Content,
    int IncludedFileCount,
    int SkippedFileCount,
    int TotalTokens,
    IReadOnlyList<PackedFileSummary> TopLargestFiles,
    IReadOnlyList<PackedFileSummary> SkippedFiles);
