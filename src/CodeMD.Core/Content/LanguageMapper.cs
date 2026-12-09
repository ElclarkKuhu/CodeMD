namespace CodeMD.Core.Content;

public static class LanguageMapper
{
    private static readonly Dictionary<string, string> ExactFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Dockerfile"] = "dockerfile",
        ["Containerfile"] = "dockerfile",
        ["Makefile"] = "makefile",
        ["GNUmakefile"] = "makefile",
        ["CMakeLists.txt"] = "cmake",
        [".bashrc"] = "bash",
        [".bash_profile"] = "bash",
        [".zshrc"] = "bash",
        [".profile"] = "bash",
        [".gitignore"] = "gitignore",
        [".codeignore"] = "gitignore",
        [".dockerignore"] = "gitignore",
        [".editorconfig"] = "ini",
        ["Jenkinsfile"] = "groovy",
        ["Vagrantfile"] = "ruby",
        ["Gemfile"] = "ruby",
        ["Rakefile"] = "ruby",
        ["Justfile"] = "makefile",
        ["Directory.Build.props"] = "xml",
        ["Directory.Build.targets"] = "xml",
        ["Directory.Packages.props"] = "xml",
        ["nuget.config"] = "xml"
    };

    private static readonly Dictionary<string, string> ExtensionMap = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cs"] = "csharp",
        [".csx"] = "csharp",
        [".fs"] = "fsharp",
        [".fsx"] = "fsharp",
        [".vb"] = "vbnet",
        [".csproj"] = "xml",
        [".fsproj"] = "xml",
        [".vbproj"] = "xml",
        [".vcxproj"] = "xml",
        [".props"] = "xml",
        [".targets"] = "xml",
        [".xaml"] = "xml",
        [".xml"] = "xml",
        [".appxmanifest"] = "xml",
        [".config"] = "xml",
        [".svg"] = "xml",
        [".ps1"] = "powershell",
        [".psm1"] = "powershell",
        [".psd1"] = "powershell",
        [".bat"] = "batch",
        [".cmd"] = "batch",
        [".sh"] = "bash",
        [".bash"] = "bash",
        [".zsh"] = "bash",
        [".c"] = "c",
        [".h"] = "cpp",
        [".hpp"] = "cpp",
        [".hh"] = "cpp",
        [".cpp"] = "cpp",
        [".cc"] = "cpp",
        [".cxx"] = "cpp",
        [".def"] = "text",
        [".js"] = "javascript",
        [".mjs"] = "javascript",
        [".cjs"] = "javascript",
        [".jsx"] = "jsx",
        [".ts"] = "typescript",
        [".mts"] = "typescript",
        [".cts"] = "typescript",
        [".tsx"] = "tsx",
        [".json"] = "json",
        [".jsonc"] = "jsonc",
        [".yaml"] = "yaml",
        [".yml"] = "yaml",
        [".toml"] = "toml",
        [".ini"] = "ini",
        [".py"] = "python",
        [".pyi"] = "python",
        [".rs"] = "rust",
        [".go"] = "go",
        [".java"] = "java",
        [".kt"] = "kotlin",
        [".kts"] = "kotlin",
        [".swift"] = "swift",
        [".rb"] = "ruby",
        [".php"] = "php",
        [".sql"] = "sql",
        [".html"] = "html",
        [".htm"] = "html",
        [".css"] = "css",
        [".scss"] = "scss",
        [".less"] = "less",
        [".md"] = "markdown",
        [".markdown"] = "markdown",
        [".tex"] = "latex",
        [".r"] = "r",
        [".lua"] = "lua",
        [".dart"] = "dart",
        [".ex"] = "elixir",
        [".exs"] = "elixir",
        [".proto"] = "protobuf",
        [".graphql"] = "graphql",
        [".gql"] = "graphql",
        [".tf"] = "hcl",
        [".sln"] = "text",
        [".txt"] = "text"
    };

    public static string GetLanguageTag(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        if (ExactFileNames.TryGetValue(fileName, out var exact))
            return exact;

        var ext = Path.GetExtension(fileName);
        if (!string.IsNullOrEmpty(ext) && ExtensionMap.TryGetValue(ext, out var mapped))
            return mapped;

        return string.Empty;
    }
}
