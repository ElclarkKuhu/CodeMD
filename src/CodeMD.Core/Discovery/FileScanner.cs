using CodeMD.Core.Content;
using CodeMD.Core.Models;
using CodeMD.Core.Tokenization;

namespace CodeMD.Core.Discovery;

public sealed class FileScanner
{
    public ScanResult Scan(PackOptions options)
    {
        var inputPaths = options.Paths.Count > 0
            ? options.Paths
            : [Directory.GetCurrentDirectory()];

        var resolvedRoots = inputPaths
            .Select(p => Path.GetFullPath(p))
            .Where(p => Directory.Exists(p) || File.Exists(p))
            .Distinct(FilesystemSafety.PathComparer)
            .ToList();

        if (resolvedRoots.Count == 0)
        {
            return new ScanResult([], "empty", [], false);
        }

        string rootName = resolvedRoots.Count == 1
            ? Path.GetFileName(resolvedRoots[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            : $"{Path.GetFileName(resolvedRoots[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))} (+{resolvedRoots.Count - 1})";

        if (string.IsNullOrWhiteSpace(rootName))
            rootName = resolvedRoots[0];

        string? canonicalOutputPath = !string.IsNullOrWhiteSpace(options.OutputPath)
            ? FilesystemSafety.GetCanonicalPath(options.OutputPath)
            : null;

        var secretScanner = new SecretScanner(options.ExtraSecretPatterns);
        var entries = new List<FileEntry>();
        var seenCanonicalFiles = new HashSet<string>(FilesystemSafety.PathComparer);
        bool usedGitAny = false;

        foreach (var root in resolvedRoots)
        {
            bool multiRoot = resolvedRoots.Count > 1;
            string prefix = multiRoot
                ? Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                : string.Empty;

            if (File.Exists(root))
            {
                var canonicalFile = FilesystemSafety.GetCanonicalPath(root);
                if (canonicalOutputPath is not null &&
                    canonicalFile.Equals(canonicalOutputPath, FilesystemSafety.PathComparison))
                {
                    continue;
                }

                if (seenCanonicalFiles.Add(canonicalFile))
                {
                    var rel = Path.GetFileName(root);
                    entries.Add(EvaluateFile(root, rel, options, secretScanner, null, isGitChanged: false));
                }
                continue;
            }

            // Directory scan
            var (dirEntries, usedGit) = ScanDirectory(
                root,
                prefix,
                options,
                secretScanner,
                canonicalOutputPath,
                seenCanonicalFiles);

            usedGitAny |= usedGit;
            entries.AddRange(dirEntries);
        }

        entries.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
        return new ScanResult(resolvedRoots, rootName, entries, usedGitAny);
    }

    private static (List<FileEntry> Entries, bool UsedGit) ScanDirectory(
        string rootDir,
        string multiRootPrefix,
        PackOptions options,
        SecretScanner secretScanner,
        string? canonicalOutputPath,
        HashSet<string> seenCanonicalFiles)
    {
        var results = new List<FileEntry>();

        // Build layered exclusion engine (Stage 4: .codeignore + defaults + user globs)
        var layeredIgnore = new IgnoreRuleEngine();
        if (options.UseDefaultExcludes)
        {
            layeredIgnore.AddRulesFromLines(IgnoreRuleEngine.DefaultNoisePatterns);
        }

        if (options.UseCodeIgnore)
        {
            LoadNestedIgnoreFiles(rootDir, ".codeignore", layeredIgnore);
        }

        if (options.Excludes.Count > 0)
        {
            layeredIgnore.AddRulesFromLines(options.Excludes);
        }

        // Stage 2: Git-Aware Resolution (Primary)
        if (options.UseGitIgnore || options.UseGitDiff || options.StagedOnly)
        {
            var gitResult = GitDiscovery.TryDiscover(
                rootDir,
                options.UseGitDiff,
                options.GitDiffRef,
                options.StagedOnly);

            if (gitResult.IsGitRepo)
            {
                foreach (var fullPath in gitResult.Files)
                {
                    var canonical = FilesystemSafety.GetCanonicalPath(fullPath);
                    if (canonicalOutputPath is not null &&
                        canonical.Equals(canonicalOutputPath, FilesystemSafety.PathComparison))
                    {
                        continue;
                    }

                    if (!seenCanonicalFiles.Add(canonical))
                        continue;

                    var rel = FilesystemSafety.NormalizeRelativePath(Path.GetRelativePath(rootDir, fullPath));
                    var displayRel = string.IsNullOrEmpty(multiRootPrefix) ? rel : $"{multiRootPrefix}/{rel}";
                    bool isChanged = gitResult.ChangedCanonicalPaths.Contains(canonical);

                    results.Add(EvaluateFile(fullPath, displayRel, options, secretScanner, layeredIgnore, isChanged, rel));
                }

                return (results, true);
            }
        }

        // Stage 3: Fallback Ignore Engine (non-Git or --no-gitignore)
        var fallbackIgnore = new IgnoreRuleEngine();
        if (options.UseDefaultExcludes)
        {
            fallbackIgnore.AddRulesFromLines(IgnoreRuleEngine.DefaultNoisePatterns);
        }

        var visitedDirs = new HashSet<string>(FilesystemSafety.PathComparer);
        WalkFallback(
            rootDir,
            rootDir,
            multiRootPrefix,
            options,
            secretScanner,
            fallbackIgnore,
            canonicalOutputPath,
            visitedDirs,
            seenCanonicalFiles,
            results);

        return (results, false);
    }

    private static void WalkFallback(
        string rootDir,
        string currentDir,
        string multiRootPrefix,
        PackOptions options,
        SecretScanner secretScanner,
        IgnoreRuleEngine ignoreEngine,
        string? canonicalOutputPath,
        HashSet<string> visitedDirs,
        HashSet<string> seenCanonicalFiles,
        List<FileEntry> results)
    {
        // Stage 1: Filesystem Safety (prevent symlink/junction infinite loops)
        var canonicalDir = FilesystemSafety.GetCanonicalPath(currentDir);
        if (!visitedDirs.Add(canonicalDir))
            return;

        var relDir = currentDir.Equals(rootDir, FilesystemSafety.PathComparison)
            ? string.Empty
            : FilesystemSafety.NormalizeRelativePath(Path.GetRelativePath(rootDir, currentDir));

        if (options.UseGitIgnore)
        {
            ignoreEngine.AddRulesFromFile(Path.Combine(currentDir, ".gitignore"), relDir);
        }

        if (options.UseCodeIgnore)
        {
            ignoreEngine.AddRulesFromFile(Path.Combine(currentDir, ".codeignore"), relDir);
        }

        IEnumerable<FileSystemInfo> children;
        try
        {
            children = new DirectoryInfo(currentDir).EnumerateFileSystemInfos();
        }
        catch
        {
            return;
        }

        foreach (var child in children)
        {
            var rel = FilesystemSafety.NormalizeRelativePath(Path.GetRelativePath(rootDir, child.FullName));
            if (child is DirectoryInfo subDir)
            {
                if (subDir.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (ignoreEngine.IsIgnored(rel, isDirectory: true))
                    continue;

                WalkFallback(
                    rootDir,
                    subDir.FullName,
                    multiRootPrefix,
                    options,
                    secretScanner,
                    ignoreEngine,
                    canonicalOutputPath,
                    visitedDirs,
                    seenCanonicalFiles,
                    results);
            }
            else if (child is FileInfo file)
            {
                var canonicalFile = FilesystemSafety.GetCanonicalPath(file.FullName);
                if (canonicalOutputPath is not null &&
                    canonicalFile.Equals(canonicalOutputPath, FilesystemSafety.PathComparison))
                {
                    continue;
                }

                if (!seenCanonicalFiles.Add(canonicalFile))
                    continue;

                var displayRel = string.IsNullOrEmpty(multiRootPrefix) ? rel : $"{multiRootPrefix}/{rel}";
                results.Add(EvaluateFile(file.FullName, displayRel, options, secretScanner, ignoreEngine, isGitChanged: false, rel));
            }
        }
    }

    private static FileEntry EvaluateFile(
        string fullPath,
        string displayRelPath,
        PackOptions options,
        SecretScanner secretScanner,
        IgnoreRuleEngine? ignoreEngine,
        bool isGitChanged,
        string? rawRelForIgnore = null)
    {
        var ignorePath = rawRelForIgnore ?? displayRelPath;
        long sizeBytes = 0;
        try
        {
            sizeBytes = new FileInfo(fullPath).Length;
        }
        catch (Exception ex)
        {
            return new FileEntry(fullPath, displayRelPath, 0, 0, FileStatus.SkippedError, ex.Message, IsGitChanged: isGitChanged);
        }

        int estTokens = TokenCounter.EstimateFromBytes(sizeBytes);

        // Stage 4: Layered Exclusions & User Include/Exclude
        if (ignoreEngine is not null && ignoreEngine.IsIgnored(ignorePath, isDirectory: false))
        {
            return new FileEntry(fullPath, displayRelPath, sizeBytes, estTokens, FileStatus.ExcludedByIgnore, "Matched ignore rules", IsGitChanged: isGitChanged);
        }

        if (options.Excludes.Count > 0 && IgnoreRuleEngine.MatchesAnyGlob(ignorePath, options.Excludes))
        {
            return new FileEntry(fullPath, displayRelPath, sizeBytes, estTokens, FileStatus.ExcludedByFilter, "Matched --exclude glob", IsGitChanged: isGitChanged);
        }

        if (options.Includes.Count > 0 && !IgnoreRuleEngine.MatchesAnyGlob(ignorePath, options.Includes))
        {
            return new FileEntry(fullPath, displayRelPath, sizeBytes, estTokens, FileStatus.ExcludedByFilter, "Did not match --include glob", IsGitChanged: isGitChanged);
        }

        // Stage 5: Secret Guardrails (On by Default)
        var (isSecret, secretReason) = secretScanner.Inspect(fullPath, displayRelPath, options.ScanSecretContent);
        if (isSecret && !options.AllowSecrets)
        {
            return new FileEntry(
                fullPath,
                displayRelPath,
                sizeBytes,
                estTokens,
                FileStatus.ExcludedSecret,
                secretReason,
                IsSecret: true,
                IsGitChanged: isGitChanged);
        }

        if (sizeBytes > options.MaxFileSizeBytes)
        {
            return new FileEntry(
                fullPath,
                displayRelPath,
                sizeBytes,
                estTokens,
                FileStatus.SkippedTooLarge,
                $"Exceeds max size ({ContentReader.FormatBytes(sizeBytes)})",
                IsSecret: isSecret,
                IsGitChanged: isGitChanged);
        }

        if (ContentReader.IsLikelyBinary(fullPath))
        {
            return new FileEntry(
                fullPath,
                displayRelPath,
                sizeBytes,
                0,
                FileStatus.SkippedBinary,
                "Binary file",
                IsSecret: isSecret,
                IsGitChanged: isGitChanged,
                IsBinary: true);
        }

        return new FileEntry(
            fullPath,
            displayRelPath,
            sizeBytes,
            estTokens,
            FileStatus.Included,
            IsSecret: isSecret,
            IsGitChanged: isGitChanged);
    }

    private static void LoadNestedIgnoreFiles(string rootDir, string fileName, IgnoreRuleEngine engine)
    {
        // Load root .codeignore first, then any nested .codeignore files (excluding .git / node_modules)
        engine.AddRulesFromFile(Path.Combine(rootDir, fileName), string.Empty);
        var stack = new Stack<string>();
        stack.Push(rootDir);
        var visited = new HashSet<string>(FilesystemSafety.PathComparer) { FilesystemSafety.GetCanonicalPath(rootDir) };

        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            IEnumerable<DirectoryInfo> subDirs;
            try
            {
                subDirs = new DirectoryInfo(dir).EnumerateDirectories();
            }
            catch
            {
                continue;
            }

            foreach (var sub in subDirs)
            {
                if (sub.Name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                    sub.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) ||
                    sub.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                    sub.Name.Equals("obj", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var canonical = FilesystemSafety.GetCanonicalPath(sub.FullName);
                if (!visited.Add(canonical))
                    continue;

                var candidate = Path.Combine(sub.FullName, fileName);
                if (File.Exists(candidate))
                {
                    var relDir = FilesystemSafety.NormalizeRelativePath(Path.GetRelativePath(rootDir, sub.FullName));
                    engine.AddRulesFromFile(candidate, relDir);
                }

                stack.Push(sub.FullName);
            }
        }
    }
}
