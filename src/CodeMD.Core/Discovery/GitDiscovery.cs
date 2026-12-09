using System.Diagnostics;
using System.Text;

namespace CodeMD.Core.Discovery;

public sealed record GitDiscoveryResult(
    bool IsGitRepo,
    string? RepoRoot,
    IReadOnlyList<string> Files,
    HashSet<string> ChangedCanonicalPaths);

public static class GitDiscovery
{
    public static GitDiscoveryResult TryDiscover(
        string targetDirectory,
        bool includeGitDiff,
        string? gitDiffRef,
        bool stagedOnly)
    {
        var repoRoot = RunGitSingleLine(targetDirectory, "rev-parse --show-toplevel");
        if (string.IsNullOrWhiteSpace(repoRoot))
        {
            return new GitDiscoveryResult(false, null, [], new HashSet<string>(FilesystemSafety.PathComparer));
        }

        var canonicalRepoRoot = FilesystemSafety.GetCanonicalPath(repoRoot);
        var changedSet = GetChangedFiles(targetDirectory);

        IReadOnlyList<string> rawRelPaths;
        if (stagedOnly)
        {
            rawRelPaths = RunGitNulDelimited(targetDirectory, "diff --cached --name-only --diff-filter=ACMR -z -- .");
            var resolvedStaged = ResolveAndFilterExisting(canonicalRepoRoot, rawRelPaths, targetDirectory);
            return new GitDiscoveryResult(true, canonicalRepoRoot, resolvedStaged, changedSet);
        }

        if (includeGitDiff)
        {
            var args = string.IsNullOrWhiteSpace(gitDiffRef)
                ? "diff --name-only --diff-filter=ACMR -z -- ."
                : $"diff --name-only --diff-filter=ACMR -z {QuoteArg(gitDiffRef)} -- .";

            var diffFiles = RunGitNulDelimited(targetDirectory, args);
            var untracked = RunGitNulDelimited(targetDirectory, "ls-files --others --exclude-standard -z -- .");
            var combined = diffFiles
                .Select(p => Path.Combine(canonicalRepoRoot, p))
                .Concat(untracked.Select(p => Path.Combine(targetDirectory, p)))
                .Where(File.Exists)
                .Select(FilesystemSafety.GetCanonicalPath)
                .Distinct(FilesystemSafety.PathComparer)
                .ToList();

            return new GitDiscoveryResult(true, canonicalRepoRoot, combined, changedSet);
        }

        // Primary: git ls-files --cached --others --exclude-standard -z
        rawRelPaths = RunGitNulDelimited(targetDirectory, "ls-files --cached --others --exclude-standard -z");
        var files = new List<string>(rawRelPaths.Count);
        var seen = new HashSet<string>(FilesystemSafety.PathComparer);

        foreach (var rel in rawRelPaths)
        {
            if (string.IsNullOrWhiteSpace(rel))
                continue;

            var full = Path.Combine(targetDirectory, rel);
            // Skip unstaged deletions and submodule directories (mode 160000)
            if (!File.Exists(full))
                continue;

            var canonical = FilesystemSafety.GetCanonicalPath(full);
            if (seen.Add(canonical))
            {
                files.Add(full);
            }
        }

        return new GitDiscoveryResult(true, canonicalRepoRoot, files, changedSet);
    }

    public static HashSet<string> GetChangedFiles(string workingDirectory)
    {
        var result = new HashSet<string>(FilesystemSafety.PathComparer);
        var repoRoot = RunGitSingleLine(workingDirectory, "rev-parse --show-toplevel");
        if (string.IsNullOrWhiteSpace(repoRoot))
            return result;

        var canonicalRoot = FilesystemSafety.GetCanonicalPath(repoRoot);
        var entries = RunGitNulDelimited(workingDirectory, "status --porcelain -z");
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.Length < 4)
                continue;

            var status = entry[..2];
            var pathPart = entry[3..];
            var full = Path.Combine(canonicalRoot, pathPart);
            if (File.Exists(full))
            {
                result.Add(FilesystemSafety.GetCanonicalPath(full));
            }

            // Renamed/copied entries in porcelain -z consume an extra NUL-terminated old path
            if (status[0] is 'R' or 'C' || status[1] is 'R' or 'C')
            {
                i++;
            }
        }

        return result;
    }

    private static List<string> ResolveAndFilterExisting(string repoRoot, IReadOnlyList<string> relPaths, string scopeDir)
    {
        var canonicalScope = FilesystemSafety.GetCanonicalPath(scopeDir);
        var files = new List<string>();
        var seen = new HashSet<string>(FilesystemSafety.PathComparer);

        foreach (var rel in relPaths)
        {
            var full = Path.Combine(repoRoot, rel);
            if (!File.Exists(full))
                continue;

            var canonical = FilesystemSafety.GetCanonicalPath(full);
            if (!canonical.StartsWith(canonicalScope, FilesystemSafety.PathComparison))
                continue;

            if (seen.Add(canonical))
                files.Add(full);
        }

        return files;
    }

    private static string? RunGitSingleLine(string workingDirectory, string arguments)
    {
        try
        {
            using var proc = StartGit(workingDirectory, arguments);
            if (proc is null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(5000);
            return proc.ExitCode == 0 ? output.Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    private static List<string> RunGitNulDelimited(string workingDirectory, string arguments)
    {
        var results = new List<string>();
        try
        {
            using var proc = StartGit(workingDirectory, arguments);
            if (proc is null) return results;

            using var ms = new MemoryStream();
            proc.StandardOutput.BaseStream.CopyTo(ms);
            proc.WaitForExit(15_000);
            if (proc.ExitCode != 0)
                return results;

            var bytes = ms.ToArray();
            int start = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] == 0)
                {
                    if (i > start)
                    {
                        results.Add(Encoding.UTF8.GetString(bytes, start, i - start));
                    }
                    start = i + 1;
                }
            }

            if (start < bytes.Length)
            {
                results.Add(Encoding.UTF8.GetString(bytes, start, bytes.Length - start));
            }
        }
        catch
        {
            // Git not installed or failed
        }

        return results;
    }

    private static Process? StartGit(string workingDirectory, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        return Process.Start(psi);
    }

    private static string QuoteArg(string value)
    {
        return "\"" + value.Replace("\"", "\\\"") + "\"";
    }
}
