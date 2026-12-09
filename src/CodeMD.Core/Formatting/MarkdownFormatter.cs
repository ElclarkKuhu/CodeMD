using System.Text;
using CodeMD.Core.Content;
using CodeMD.Core.Discovery;
using CodeMD.Core.Models;

namespace CodeMD.Core.Formatting;

public static class MarkdownFormatter
{
    public static string Format(
        string rootName,
        string asciiTree,
        IReadOnlyList<(FileEntry Entry, ReadFileResult Read)> files,
        PackOptions options)
    {
        if (options.TreeOnly)
        {
            return asciiTree + "\n";
        }

        var sb = new StringBuilder(capacity: 32 * 1024);
        sb.Append("# Project Context: ").AppendLine(rootName);
        sb.AppendLine();

        if (options.IncludeDirectoryTree)
        {
            sb.AppendLine("## Directory Structure");
            sb.AppendLine();
            sb.AppendLine("```text");
            sb.AppendLine(asciiTree);
            sb.AppendLine("```");
            sb.AppendLine();
        }

        // Elevate root README via canonical path comparison
        string? elevatedReadmeCanonical = null;
        if (options.ElevateReadme)
        {
            var readme = files.FirstOrDefault(f =>
                f.Read.Success && IsRootReadme(f.Entry.RelativePath));

            if (readme.Entry is not null)
            {
                elevatedReadmeCanonical = FilesystemSafety.GetCanonicalPath(readme.Entry.Path);
                sb.Append("## Project Overview (").Append(readme.Entry.RelativePath).AppendLine(")");
                sb.AppendLine();
                sb.AppendLine(readme.Read.Content.TrimEnd());
                sb.AppendLine();
            }
        }

        sb.AppendLine("## Source Files");
        sb.AppendLine();

        foreach (var (entry, read) in files)
        {
            if (elevatedReadmeCanonical is not null &&
                FilesystemSafety.GetCanonicalPath(entry.Path).Equals(elevatedReadmeCanonical, FilesystemSafety.PathComparison))
            {
                continue;
            }

            sb.Append("### File: ").AppendLine(entry.RelativePath);
            sb.AppendLine();

            if (!read.Success)
            {
                sb.Append("> *Skipped: ").Append(read.SkipReason ?? "Unreadable").AppendLine("*");
                sb.AppendLine();
                continue;
            }

            string body = options.LineNumbers
                ? AddLineNumbers(read.Content)
                : read.Content;

            string fence = ComputeDynamicFence(body);
            string lang = LanguageMapper.GetLanguageTag(entry.RelativePath);

            sb.Append(fence).AppendLine(lang);
            sb.Append(body);
            if (!body.EndsWith('\n'))
                sb.AppendLine();
            sb.AppendLine(fence);
            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static string ComputeDynamicFence(string content)
    {
        int maxRun = 0;
        int currentRun = 0;
        foreach (char c in content)
        {
            if (c == '`')
            {
                currentRun++;
                if (currentRun > maxRun) maxRun = currentRun;
            }
            else
            {
                currentRun = 0;
            }
        }

        return new string('`', Math.Max(3, maxRun + 1));
    }

    public static string AddLineNumbers(string content)
    {
        var lines = content.Split('\n');
        int width = lines.Length.ToString().Length;
        var sb = new StringBuilder(content.Length + lines.Length * (width + 4));
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append((i + 1).ToString().PadLeft(width)).Append(" | ").Append(lines[i]);
        }
        return sb.ToString();
    }

    private static bool IsRootReadme(string relativePath)
    {
        if (relativePath.Contains('/'))
            return false;

        var name = Path.GetFileNameWithoutExtension(relativePath);
        return name.Equals("README", StringComparison.OrdinalIgnoreCase);
    }
}
