using CodeMD.Core.Models;

namespace CodeMD.Core.Config;

public static class PresetRegistry
{
    public static readonly IReadOnlyDictionary<string, PresetDefinition> BuiltIn =
        new Dictionary<string, PresetDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["full"] = new PresetDefinition
            {
                Name = "full",
                DisplayName = "LLM Full",
                Description = "Full project context with directory tree and elevated README.",
                IncludeDirectoryTree = true,
                ElevateReadme = true,
                LineNumbers = false
            },
            ["arch"] = new PresetDefinition
            {
                Name = "arch",
                DisplayName = "Architecture Snapshot",
                Description = "Directory tree, docs, configs, and project manifests only.",
                IncludeDirectoryTree = true,
                ElevateReadme = true,
                Includes =
                [
                    "*.md", "*.sln", "*.csproj", "*.vcxproj", "package.json", "tsconfig.json",
                    "Cargo.toml", "pyproject.toml", "go.mod", "Dockerfile", "docker-compose*.yml",
                    "*.yaml", "*.yml", "*.json", "AppxManifest.xml"
                ]
            },
            ["diff"] = new PresetDefinition
            {
                Name = "diff",
                DisplayName = "PR / Debug Focus",
                Description = "Only Git-modified files with line numbers enabled.",
                UseGitDiff = true,
                IncludeDirectoryTree = true,
                ElevateReadme = false,
                LineNumbers = true
            }
        };

    public static IReadOnlyList<PresetDefinition> GetAll(GlobalConfig config)
    {
        var list = BuiltIn.Values.ToList();
        foreach (var custom in config.CustomPresets.Values)
        {
            list.RemoveAll(p => p.Name.Equals(custom.Name, StringComparison.OrdinalIgnoreCase));
            list.Add(custom);
        }
        return list;
    }

    public static bool TryApply(string presetName, PackOptions options, GlobalConfig config)
    {
        PresetDefinition? preset = null;
        if (config.CustomPresets.TryGetValue(presetName, out var custom))
            preset = custom;
        else if (BuiltIn.TryGetValue(presetName, out var builtIn))
            preset = builtIn;

        if (preset is null)
            return false;

        options.Preset = preset.Name;
        if (preset.Format.HasValue) options.Format = preset.Format.Value;
        if (preset.TreeOnly.HasValue) options.TreeOnly = preset.TreeOnly.Value;
        if (preset.IncludeDirectoryTree.HasValue) options.IncludeDirectoryTree = preset.IncludeDirectoryTree.Value;
        if (preset.ElevateReadme.HasValue) options.ElevateReadme = preset.ElevateReadme.Value;
        if (preset.LineNumbers.HasValue) options.LineNumbers = preset.LineNumbers.Value;
        if (preset.UseGitDiff.HasValue) options.UseGitDiff = preset.UseGitDiff.Value;
        if (preset.MaxFileSizeBytes.HasValue) options.MaxFileSizeBytes = preset.MaxFileSizeBytes.Value;
        if (preset.MaxFileLines.HasValue) options.MaxFileLines = preset.MaxFileLines.Value;

        if (preset.Includes.Count > 0 && options.Includes.Count == 0)
            options.Includes.AddRange(preset.Includes);
        if (preset.Excludes.Count > 0)
            options.Excludes.AddRange(preset.Excludes);

        return true;
    }
}
