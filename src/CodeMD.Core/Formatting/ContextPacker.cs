using CodeMD.Core.Content;
using CodeMD.Core.Discovery;
using CodeMD.Core.Models;
using CodeMD.Core.Tokenization;

namespace CodeMD.Core.Formatting;

public sealed class ContextPacker
{
    private readonly FileScanner _scanner = new();

    public PackResult Pack(PackOptions options, AccurateTokenCounter? accurateCounter = null)
    {
        var scan = _scanner.Scan(options);
        return PackFromScan(scan, options, accurateCounter);
    }

    public PackResult PackFromScan(ScanResult scan, PackOptions options, AccurateTokenCounter? accurateCounter = null)
    {
        IEnumerable<FileEntry> selected = options.ExplicitIncludedRelativePaths is not null
            ? scan.Files.Where(f => options.ExplicitIncludedRelativePaths.Contains(f.RelativePath))
            : scan.Files.Where(f => f.Status == FileStatus.Included);

        var selectedList = selected.ToList();
        var asciiTree = TreeBuilder.BuildAsciiTree(scan.RootName, selectedList.Select(f => f.RelativePath));

        var readEntries = new List<(FileEntry Entry, ReadFileResult Read, int Tokens)>(selectedList.Count);
        var summaries = new List<PackedFileSummary>(selectedList.Count);
        var skipped = new List<PackedFileSummary>();

        int totalTokens = 0;
        int includedCount = 0;

        foreach (var entry in selectedList)
        {
            if (options.TreeOnly)
            {
                includedCount++;
                continue;
            }

            var read = ContentReader.ReadNormalized(
                entry.Path,
                options.MaxFileSizeBytes,
                options.MaxFileLines,
                options.NormalizeLineEndings);

            if (!read.Success)
            {
                readEntries.Add((entry, read, 0));
                skipped.Add(new PackedFileSummary(entry.RelativePath, 0, entry.SizeBytes, read.WasTruncated, read.SkipReason));
                continue;
            }

            int tokens = accurateCounter is not null
                ? accurateCounter.CountTokens(read.Content)
                : (entry.ExactTokens ?? TokenCounter.EstimateFromText(read.Content));

            totalTokens += tokens;
            includedCount++;
            readEntries.Add((entry, read, tokens));
            summaries.Add(new PackedFileSummary(entry.RelativePath, tokens, entry.SizeBytes, false));
        }

        string formatted = options.Format == OutputFormat.Xml
            ? XmlFormatter.Format(scan.RootName, asciiTree, readEntries, totalTokens, options)
            : MarkdownFormatter.Format(
                scan.RootName,
                asciiTree,
                readEntries.Select(r => (r.Entry, r.Read)).ToList(),
                options);

        var top5 = summaries
            .OrderByDescending(s => s.Tokens)
            .Take(5)
            .ToList();

        return new PackResult(
            scan.RootName,
            options.Format,
            formatted,
            includedCount,
            skipped.Count,
            totalTokens,
            top5,
            skipped);
    }
}
