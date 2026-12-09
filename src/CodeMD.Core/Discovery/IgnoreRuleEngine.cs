using System.Text;
using System.Text.RegularExpressions;

namespace CodeMD.Core.Discovery;

public sealed record IgnoreRule(
    string BaseRelativeDir,
    string RawPattern,
    bool IsNegated,
    bool DirectoryOnly,
    bool Anchored,
    Regex Matcher);

public sealed class IgnoreRuleEngine
{
    private readonly List<IgnoreRule> _rules = [];

    public static readonly string[] DefaultNoisePatterns =
    [
        ".git/",
        ".svn/",
        ".hg/",
        "node_modules/",
        "bin/",
        "obj/",
        "dist/",
        "build/",
        "out/",
        ".vs/",
        ".idea/",
        ".vscode/",
        "__pycache__/",
        ".pytest_cache/",
        ".mypy_cache/",
        "target/",
        "packages/",
        "TestResults/",
        "package-lock.json",
        "Cargo.lock",
        "pnpm-lock.yaml",
        "yarn.lock",
        "poetry.lock",
        "composer.lock",
        "Gemfile.lock",
        "*.exe",
        "*.dll",
        "*.pdb",
        "*.obj",
        "*.o",
        "*.a",
        "*.lib",
        "*.so",
        "*.dylib",
        "*.class",
        "*.pyc",
        "*.pyo",
        "*.wasm",
        "*.min.js",
        "*.min.css",
        "*.map",
        "*.png",
        "*.jpg",
        "*.jpeg",
        "*.gif",
        "*.ico",
        "*.bmp",
        "*.webp",
        "*.mp3",
        "*.mp4",
        "*.wav",
        "*.avi",
        "*.zip",
        "*.tar",
        "*.gz",
        "*.7z",
        "*.rar",
        "*.pdf",
        "*.woff",
        "*.woff2",
        "*.ttf",
        "*.eot",
        "*.otf",
        "*.suo",
        "*.user",
        "*.db",
        "*.sqlite",
        "*.sqlite3"
    ];

    public void AddRulesFromLines(IEnumerable<string> lines, string baseRelativeDir = "")
    {
        var normalizedBase = FilesystemSafety.NormalizeRelativePath(baseRelativeDir);
        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var trimmedStart = line.TrimStart();
            if (trimmedStart.StartsWith('#'))
                continue;

            // Strip unescaped trailing spaces
            line = TrimTrailingUnescapedSpaces(line);
            if (line.Length == 0)
                continue;

            bool isNegated = false;
            if (line.StartsWith('!'))
            {
                isNegated = true;
                line = line[1..];
            }
            else if (line.StartsWith("\\#") || line.StartsWith("\\!"))
            {
                line = line[1..];
            }

            bool dirOnly = line.EndsWith('/');
            if (dirOnly)
            {
                line = line.TrimEnd('/');
            }

            if (line.Length == 0)
                continue;

            bool anchored = line.StartsWith('/') || line.Contains('/');
            if (line.StartsWith('/'))
            {
                line = line[1..];
            }

            var regex = CompileGlobToRegex(line, anchored, dirOnly);
            _rules.Add(new IgnoreRule(normalizedBase, rawLine, isNegated, dirOnly, anchored, regex));
        }
    }

    public void AddRulesFromFile(string ignoreFilePath, string baseRelativeDir = "")
    {
        if (!File.Exists(ignoreFilePath))
            return;

        try
        {
            AddRulesFromLines(File.ReadLines(ignoreFilePath), baseRelativeDir);
        }
        catch
        {
            // Ignore unreadable ignore files
        }
    }

    public bool IsIgnored(string relativePath, bool isDirectory)
    {
        var norm = FilesystemSafety.NormalizeRelativePath(relativePath);
        bool ignored = false;

        foreach (var rule in _rules)
        {
            if (rule.DirectoryOnly && !isDirectory)
            {
                // A directory-only rule also ignores any file nested inside that directory
                if (!MatchesDirectoryPrefix(norm, rule))
                    continue;

                ignored = !rule.IsNegated;
                continue;
            }

            var candidate = norm;
            if (!string.IsNullOrEmpty(rule.BaseRelativeDir))
            {
                if (!norm.StartsWith(rule.BaseRelativeDir + "/", StringComparison.OrdinalIgnoreCase) &&
                    !norm.Equals(rule.BaseRelativeDir, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                candidate = norm.Length > rule.BaseRelativeDir.Length
                    ? norm[(rule.BaseRelativeDir.Length + 1)..]
                    : string.Empty;
            }

            if (candidate.Length > 0 && rule.Matcher.IsMatch(candidate))
            {
                ignored = !rule.IsNegated;
            }
        }

        return ignored;
    }

    public static bool MatchesAnyGlob(string relativePath, IEnumerable<string> globs)
    {
        var norm = FilesystemSafety.NormalizeRelativePath(relativePath);
        var fileName = Path.GetFileName(norm);

        foreach (var raw in globs)
        {
            var pattern = raw.Replace('\\', '/').Trim();
            if (pattern.Length == 0)
                continue;

            bool dirOnly = pattern.EndsWith('/');
            if (dirOnly)
                pattern = pattern.TrimEnd('/');

            bool anchored = pattern.Contains('/');
            if (pattern.StartsWith('/'))
                pattern = pattern[1..];

            var regex = CompileGlobToRegex(pattern, anchored, dirOnly);
            if (regex.IsMatch(norm) || (!anchored && regex.IsMatch(fileName)))
                return true;
        }

        return false;
    }

    private static bool MatchesDirectoryPrefix(string normPath, IgnoreRule rule)
    {
        var candidate = normPath;
        if (!string.IsNullOrEmpty(rule.BaseRelativeDir))
        {
            if (!normPath.StartsWith(rule.BaseRelativeDir + "/", StringComparison.OrdinalIgnoreCase))
                return false;
            candidate = normPath[(rule.BaseRelativeDir.Length + 1)..];
        }

        var parts = candidate.Split('/');
        if (parts.Length <= 1)
            return false;

        var sb = new StringBuilder();
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (i > 0) sb.Append('/');
            sb.Append(parts[i]);
            if (rule.Matcher.IsMatch(sb.ToString()))
                return true;
        }

        return false;
    }

    private static Regex CompileGlobToRegex(string pattern, bool anchored, bool dirOnly)
    {
        var sb = new StringBuilder();
        sb.Append(anchored ? "^" : "(^|.*/)");

        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '*')
            {
                if (i + 1 < pattern.Length && pattern[i + 1] == '*')
                {
                    // Handle **/ or /** or **
                    if (i + 2 < pattern.Length && pattern[i + 2] == '/')
                    {
                        sb.Append("(.*/)?");
                        i += 2;
                    }
                    else
                    {
                        sb.Append(".*");
                        i++;
                    }
                }
                else
                {
                    sb.Append("[^/]*");
                }
            }
            else if (c == '?')
            {
                sb.Append("[^/]");
            }
            else if (c == '[')
            {
                int close = pattern.IndexOf(']', i + 1);
                if (close > i)
                {
                    var cls = pattern[(i + 1)..close];
                    if (cls.StartsWith('!'))
                        cls = "^" + cls[1..];
                    sb.Append('[').Append(cls).Append(']');
                    i = close;
                }
                else
                {
                    sb.Append("\\[");
                }
            }
            else
            {
                sb.Append(Regex.Escape(c.ToString()));
            }
        }

        sb.Append(dirOnly ? "(/.*)?$" : "$");

        var options = RegexOptions.Compiled | RegexOptions.CultureInvariant;
        if (OperatingSystem.IsWindows())
            options |= RegexOptions.IgnoreCase;

        return new Regex(sb.ToString(), options);
    }

    private static string TrimTrailingUnescapedSpaces(string line)
    {
        int end = line.Length - 1;
        while (end >= 0 && line[end] == ' ')
        {
            if (end > 0 && line[end - 1] == '\\')
                break;
            end--;
        }
        return line[..(end + 1)].Replace("\\ ", " ");
    }
}
