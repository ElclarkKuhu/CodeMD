using System.Text.Json.Serialization;

namespace CodeMD.Core.Models;

public sealed class GlobalConfig
{
    public OutputFormat DefaultFormat { get; set; } = OutputFormat.Markdown;
    public int ContextBudgetTokens { get; set; } = 128_000;
    public string TokenizerEncoding { get; set; } = "o200k_base";
    public bool EnableToastByDefault { get; set; } = true;
    public long DefaultMaxFileSizeBytes { get; set; } = 1024 * 1024;
    public int DefaultMaxFileLines { get; set; } = 10_000;
    public List<string> ExtraSecretPatterns { get; set; } = [];
    public Dictionary<string, PresetDefinition> CustomPresets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class PresetDefinition
{
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public OutputFormat? Format { get; set; }
    public bool? TreeOnly { get; set; }
    public bool? IncludeDirectoryTree { get; set; }
    public bool? ElevateReadme { get; set; }
    public bool? LineNumbers { get; set; }
    public bool? UseGitDiff { get; set; }
    public long? MaxFileSizeBytes { get; set; }
    public int? MaxFileLines { get; set; }
    public List<string> Includes { get; set; } = [];
    public List<string> Excludes { get; set; } = [];
}

public sealed class ProjectState
{
    public string RootPath { get; set; } = "";
    public string LastPreset { get; set; } = "full";
    public OutputFormat Format { get; set; } = OutputFormat.Markdown;
    public bool IncludeDirectoryTree { get; set; } = true;
    public bool ElevateReadme { get; set; } = true;
    public bool LineNumbers { get; set; }
    public bool SkipSecrets { get; set; } = true;
    public List<string> UncheckedRelativePaths { get; set; } = [];
    public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StateStoreFile
{
    public Dictionary<string, ProjectState> Projects { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ToastPayloadManifest
{
    public string RootName { get; set; } = "";
    public int FileCount { get; set; }
    public int TotalTokens { get; set; }
    public string? LargestFileName { get; set; }
    public int LargestFileTokens { get; set; }
    public string PayloadTempFile { get; set; } = "";
    public string FormatExtension { get; set; } = ".md";
    public List<string> TargetPaths { get; set; } = [];
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(GlobalConfig))]
[JsonSerializable(typeof(StateStoreFile))]
[JsonSerializable(typeof(ToastPayloadManifest))]
public partial class CodeMdJsonContext : JsonSerializerContext
{
}
