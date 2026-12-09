using CodeMD.Core.Models;

namespace CodeMD.Cli;

public sealed class CliArguments
{
    public PackOptions PackOptions { get; } = new();
    public bool CopyToClipboard { get; set; }
    public bool WriteStdout { get; set; }
    public bool LaunchUi { get; set; }
    public bool ShowToast { get; set; }
    public bool ShowStats { get; set; }
    public bool ShowHelp { get; set; }
    public bool ShowVersion { get; set; }
    public string? ExplicitOutputPath { get; set; }

    public static (CliArguments? Args, string? Error) Parse(string[] rawArgs, GlobalConfig config)
    {
        var result = new CliArguments();
        result.PackOptions.Format = config.DefaultFormat;
        result.PackOptions.MaxFileSizeBytes = config.DefaultMaxFileSizeBytes;
        result.PackOptions.MaxFileLines = config.DefaultMaxFileLines;
        result.PackOptions.ExtraSecretPatterns.AddRange(config.ExtraSecretPatterns);

        for (int i = 0; i < rawArgs.Length; i++)
        {
            var arg = rawArgs[i];

            switch (arg)
            {
                case "-h":
                case "--help":
                    result.ShowHelp = true;
                    return (result, null);

                case "--version":
                    result.ShowVersion = true;
                    return (result, null);

                case "-c":
                case "--copy":
                    result.CopyToClipboard = true;
                    break;

                case "-o":
                case "--output":
                    if (!TryNext(rawArgs, ref i, out var outPath))
                        return (null, "Missing value for --output.");
                    result.ExplicitOutputPath = outPath;
                    break;

                case "--stdout":
                    result.WriteStdout = true;
                    break;

                case "--ui":
                    result.LaunchUi = true;
                    break;

                case "-f":
                case "--format":
                    if (!TryNext(rawArgs, ref i, out var fmt))
                        return (null, "Missing value for --format (expected md or xml).");
                    if (fmt.Equals("md", StringComparison.OrdinalIgnoreCase) || fmt.Equals("markdown", StringComparison.OrdinalIgnoreCase))
                        result.PackOptions.Format = OutputFormat.Markdown;
                    else if (fmt.Equals("xml", StringComparison.OrdinalIgnoreCase))
                        result.PackOptions.Format = OutputFormat.Xml;
                    else
                        return (null, $"Unsupported format '{fmt}'. Expected 'md' or 'xml'.");
                    break;

                case "-p":
                case "--preset":
                    if (!TryNext(rawArgs, ref i, out var preset))
                        return (null, "Missing value for --preset.");
                    result.PackOptions.Preset = preset;
                    break;

                case "-i":
                case "--include":
                    if (!TryNext(rawArgs, ref i, out var inc))
                        return (null, "Missing value for --include.");
                    result.PackOptions.Includes.Add(inc);
                    break;

                case "-e":
                case "--exclude":
                    if (!TryNext(rawArgs, ref i, out var exc))
                        return (null, "Missing value for --exclude.");
                    result.PackOptions.Excludes.Add(exc);
                    break;

                case "--git-diff":
                    result.PackOptions.UseGitDiff = true;
                    if (i + 1 < rawArgs.Length && !rawArgs[i + 1].StartsWith('-'))
                    {
                        var candidate = rawArgs[i + 1];
                        if (!Directory.Exists(candidate) && !File.Exists(candidate))
                        {
                            result.PackOptions.GitDiffRef = candidate;
                            i++;
                        }
                    }
                    break;

                case "--staged":
                    result.PackOptions.StagedOnly = true;
                    break;

                case "-t":
                case "--tree-only":
                    result.PackOptions.TreeOnly = true;
                    break;

                case "-n":
                case "--line-numbers":
                    result.PackOptions.LineNumbers = true;
                    break;

                case "--max-size":
                    if (!TryNext(rawArgs, ref i, out var sizeStr) || !TryParseByteSize(sizeStr, out var bytes))
                        return (null, "Invalid value for --max-size (examples: 500KB, 2MB).");
                    result.PackOptions.MaxFileSizeBytes = bytes;
                    break;

                case "--max-lines":
                    if (!TryNext(rawArgs, ref i, out var linesStr) || !int.TryParse(linesStr, out var lines) || lines <= 0)
                        return (null, "Invalid positive integer for --max-lines.");
                    result.PackOptions.MaxFileLines = lines;
                    break;

                case "--allow-secrets":
                    result.PackOptions.AllowSecrets = true;
                    break;

                case "--no-gitignore":
                    result.PackOptions.UseGitIgnore = false;
                    break;

                case "--no-codeignore":
                    result.PackOptions.UseCodeIgnore = false;
                    break;

                case "--no-defaults":
                    result.PackOptions.UseDefaultExcludes = false;
                    break;

                case "--toast":
                    result.ShowToast = true;
                    break;

                case "--stats":
                    result.ShowStats = true;
                    break;

                case "--paths-file":
                    if (!TryNext(rawArgs, ref i, out var pathsFile) || !File.Exists(pathsFile))
                        return (null, "Invalid or missing file for --paths-file.");
                    foreach (var line in File.ReadLines(pathsFile))
                    {
                        var trimmed = line.Trim().Trim('"');
                        if (!string.IsNullOrEmpty(trimmed))
                            result.PackOptions.Paths.Add(trimmed);
                    }
                    break;

                default:
                    if (arg.StartsWith('-'))
                        return (null, $"Unknown option '{arg}'. Use --help for usage.");
                    result.PackOptions.Paths.Add(arg);
                    break;
            }
        }

        if (result.PackOptions.Paths.Count == 0)
        {
            result.PackOptions.Paths.Add(Directory.GetCurrentDirectory());
        }

        return (result, null);
    }

    private static bool TryNext(string[] args, ref int index, out string value)
    {
        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            return false;
        }
        value = args[++index];
        return true;
    }

    public static bool TryParseByteSize(string input, out long bytes)
    {
        bytes = 0;
        var s = input.Trim().ToUpperInvariant();
        long multiplier = 1;

        if (s.EndsWith("GB")) { multiplier = 1024L * 1024 * 1024; s = s[..^2]; }
        else if (s.EndsWith("MB")) { multiplier = 1024L * 1024; s = s[..^2]; }
        else if (s.EndsWith("KB")) { multiplier = 1024L; s = s[..^2]; }
        else if (s.EndsWith('B')) { s = s[..^1]; }

        if (!double.TryParse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture, out var val) || val <= 0)
            return false;

        bytes = (long)(val * multiplier);
        return bytes > 0;
    }

    public static string HelpText => """
        CodeMD v2 — Fast LLM context packer for Windows 11

        Usage: codemd [paths...] [options]

        Options:
          -c, --copy               Copy output directly to the Windows clipboard
          -o, --output <path>      Write output to a specific file (default: code.md)
              --stdout             Stream packed output to stdout for piping
              --ui                 Launch CodeMD.App Quick Picker with given paths
          -f, --format <md|xml>    Output format (default: md)
          -p, --preset <name>      Apply preset (full, arch, diff, or custom)
          -i, --include <glob>     Repeatable allow-list pattern
          -e, --exclude <glob>     Repeatable ignore pattern
              --git-diff [ref]     Pack files modified in working tree or vs <ref>
              --staged             Pack only Git staged files
          -t, --tree-only          Output ASCII directory tree only
          -n, --line-numbers       Prefix each source line with 1-based line number
              --max-size <size>    Per-file size cap (e.g., 500KB, 2MB)
              --max-lines <num>    Per-file line cap (default: 10000)
              --allow-secrets      Override default secret-file blocking
              --no-gitignore       Disable .gitignore filtering
              --no-codeignore      Disable .codeignore filtering
              --no-defaults        Disable default noise filters
              --paths-file <file>  Read target paths from a newline-delimited file
              --toast              Show interactive Windows Toast summary
              --stats              Print file count, token total, and top 5 largest files
          -h, --help               Show this help text
              --version            Show version

        Exit Codes:
          0  Success
          1  I/O or runtime error
          2  Invalid arguments
          3  Zero files matched
        """;
}
