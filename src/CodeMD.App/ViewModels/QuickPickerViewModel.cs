using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using CodeMD.App.Models;
using CodeMD.Core.Config;
using CodeMD.Core.Discovery;
using CodeMD.Core.Formatting;
using CodeMD.Core.Models;
using CodeMD.Core.Tokenization;
using Microsoft.UI.Dispatching;

namespace CodeMD.App.ViewModels;

public sealed class QuickPickerViewModel : INotifyPropertyChanged
{
    private readonly ConfigStore _configStore = new();
    private readonly FileScanner _scanner = new();
    private readonly ContextPacker _packer = new();
    private readonly GlobalConfig _globalConfig;
    private readonly AccurateTokenCounter _accurateCounter;

    private CancellationTokenSource? _tokenCts;
    private ScanResult? _currentScan;
    private string _searchQuery = "";
    private bool _filterGitChanged;
    private bool _showIgnored;
    private bool _isXmlFormat;
    private bool _includeDirectoryTree = true;
    private bool _elevateReadme = true;
    private bool _lineNumbers;
    private bool _skipSecrets = true;
    private string _selectedPresetName = "full";
    private int _selectedFileCount;
    private int _selectedTokenCount;
    private string _statusMessage = "Ready";

    public ObservableCollection<FileTreeNode> RootNodes { get; } = [];
    public ObservableCollection<FileTreeNode> TopHeavyFiles { get; } = [];
    public ObservableCollection<PresetDefinition> Presets { get; } = [];
    public List<FileTreeNode> AllFileNodes { get; } = [];

    public int ContextBudgetTokens => _globalConfig.ContextBudgetTokens;
    public double BudgetPercent => Math.Min(100.0, ContextBudgetTokens > 0 ? (SelectedTokenCount * 100.0 / ContextBudgetTokens) : 0);
    public string FooterReadout => $"Selected: {SelectedFileCount} files | ~{TokenCounter.FormatTokenCount(SelectedTokenCount)} tokens (Budget: {TokenCounter.FormatTokenCount(ContextBudgetTokens)})";

    public QuickPickerViewModel()
    {
        _globalConfig = _configStore.LoadGlobalConfig();
        _accurateCounter = new AccurateTokenCounter(_globalConfig.TokenizerEncoding);
        foreach (var preset in PresetRegistry.GetAll(_globalConfig))
            Presets.Add(preset);
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set { if (_searchQuery != value) { _searchQuery = value; OnPropertyChanged(); ApplyTreeFilters(); } }
    }

    public bool FilterGitChanged
    {
        get => _filterGitChanged;
        set { if (_filterGitChanged != value) { _filterGitChanged = value; OnPropertyChanged(); ApplyTreeFilters(); } }
    }

    public bool ShowIgnored
    {
        get => _showIgnored;
        set { if (_showIgnored != value) { _showIgnored = value; OnPropertyChanged(); ApplyTreeFilters(); } }
    }

    public bool IsXmlFormat
    {
        get => _isXmlFormat;
        set { if (_isXmlFormat != value) { _isXmlFormat = value; OnPropertyChanged(); } }
    }

    public bool IncludeDirectoryTree
    {
        get => _includeDirectoryTree;
        set { if (_includeDirectoryTree != value) { _includeDirectoryTree = value; OnPropertyChanged(); } }
    }

    public bool ElevateReadme
    {
        get => _elevateReadme;
        set { if (_elevateReadme != value) { _elevateReadme = value; OnPropertyChanged(); } }
    }

    public bool LineNumbers
    {
        get => _lineNumbers;
        set { if (_lineNumbers != value) { _lineNumbers = value; OnPropertyChanged(); } }
    }

    public bool SkipSecrets
    {
        get => _skipSecrets;
        set
        {
            if (_skipSecrets != value)
            {
                _skipSecrets = value;
                OnPropertyChanged();
                foreach (var node in AllFileNodes.Where(n => n.IsSecret))
                {
                    node.SetCheckedRecursive(!_skipSecrets);
                }
                RefreshAggregates();
            }
        }
    }

    public string SelectedPresetName
    {
        get => _selectedPresetName;
        set { if (_selectedPresetName != value) { _selectedPresetName = value; OnPropertyChanged(); ApplyPreset(value); } }
    }

    public int SelectedFileCount
    {
        get => _selectedFileCount;
        private set { _selectedFileCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(FooterReadout)); }
    }

    public int SelectedTokenCount
    {
        get => _selectedTokenCount;
        private set { _selectedTokenCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(FooterReadout)); OnPropertyChanged(nameof(BudgetPercent)); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set { _statusMessage = value; OnPropertyChanged(); }
    }

    public void LoadTargets(IReadOnlyList<string> paths, DispatcherQueue dispatcher)
    {
        var effectivePaths = paths.Count > 0 ? paths.ToList() : [Directory.GetCurrentDirectory()];

        // Restore saved project state for single-root workspaces
        ProjectState? savedState = effectivePaths.Count == 1
            ? _configStore.LoadProjectState(effectivePaths[0])
            : null;

        if (savedState is not null)
        {
            _selectedPresetName = savedState.LastPreset;
            _isXmlFormat = savedState.Format == OutputFormat.Xml;
            _includeDirectoryTree = savedState.IncludeDirectoryTree;
            _elevateReadme = savedState.ElevateReadme;
            _lineNumbers = savedState.LineNumbers;
            _skipSecrets = savedState.SkipSecrets;
        }

        var options = BuildCurrentPackOptions(effectivePaths);
        _currentScan = _scanner.Scan(options);
        BuildTree(_currentScan, savedState);
        RefreshAggregates();
        StartAccurateTokenization(dispatcher);
    }

    public void AddDroppedPaths(IEnumerable<string> droppedPaths, DispatcherQueue dispatcher)
    {
        var combined = (_currentScan?.Roots ?? []).Concat(droppedPaths).Distinct(FilesystemSafety.PathComparer).ToList();
        LoadTargets(combined, dispatcher);
    }

    public void UncheckHeavyFiles(int threshold = 10_000)
    {
        foreach (var node in AllFileNodes.Where(n => n.Tokens > threshold))
        {
            node.SetCheckedRecursive(false);
        }
        RefreshAggregates();
    }

    public void SkipSingleFile(FileTreeNode node)
    {
        node.SetCheckedRecursive(false);
        RefreshAggregates();
    }

    public void SaveExclusionsToCodeIgnore()
    {
        if (_currentScan is null || _currentScan.Roots.Count == 0)
            return;

        var primaryRoot = _currentScan.Roots[0];
        var targetDir = Directory.Exists(primaryRoot) ? primaryRoot : Path.GetDirectoryName(primaryRoot);
        if (string.IsNullOrEmpty(targetDir))
            return;

        var codeIgnorePath = Path.Combine(targetDir, ".codeignore");
        var existing = File.Exists(codeIgnorePath)
            ? new HashSet<string>(File.ReadAllLines(codeIgnorePath).Select(l => l.Trim()), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var toAppend = AllFileNodes
            .Where(n => n.IsChecked == false && !n.IsIgnored && !n.IsSecret)
            .Select(n => n.RelativePath)
            .Where(p => !existing.Contains(p))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (toAppend.Count == 0)
        {
            StatusMessage = "No new exclusions to save.";
            return;
        }

        using var writer = new StreamWriter(codeIgnorePath, append: true);
        if (existing.Count == 0)
            writer.WriteLine("# Managed by CodeMD v2");
        foreach (var rel in toAppend)
            writer.WriteLine(rel);

        StatusMessage = $"Added {toAppend.Count} path(s) to .codeignore";
    }

    public PackResult PackSelected()
    {
        if (_currentScan is null)
            throw new InvalidOperationException("No scan loaded.");

        var selectedPaths = AllFileNodes
            .Where(n => n.IsChecked == true)
            .Select(n => n.RelativePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var options = BuildCurrentPackOptions(_currentScan.Roots.ToList());
        options.ExplicitIncludedRelativePaths = selectedPaths;
        options.AllowSecrets = AllFileNodes.Any(n => n.IsChecked == true && n.IsSecret);

        PersistState();
        return _packer.PackFromScan(_currentScan, options);
    }

    public void PersistState()
    {
        if (_currentScan is null || _currentScan.Roots.Count != 1)
            return;

        var uncheckedPaths = AllFileNodes
            .Where(n => n.IsChecked == false && !n.IsIgnored)
            .Select(n => n.RelativePath)
            .ToList();

        _configStore.SaveProjectState(_currentScan.Roots[0], new ProjectState
        {
            LastPreset = SelectedPresetName,
            Format = IsXmlFormat ? OutputFormat.Xml : OutputFormat.Markdown,
            IncludeDirectoryTree = IncludeDirectoryTree,
            ElevateReadme = ElevateReadme,
            LineNumbers = LineNumbers,
            SkipSecrets = SkipSecrets,
            UncheckedRelativePaths = uncheckedPaths
        });
    }

    public void RefreshAggregates()
    {
        var checkedFiles = AllFileNodes.Where(n => n.IsChecked == true).ToList();
        SelectedFileCount = checkedFiles.Count;
        SelectedTokenCount = checkedFiles.Sum(n => n.Tokens);

        TopHeavyFiles.Clear();
        foreach (var heavy in checkedFiles.OrderByDescending(n => n.Tokens).Take(5))
        {
            TopHeavyFiles.Add(heavy);
        }
    }

    private void BuildTree(ScanResult scan, ProjectState? savedState)
    {
        RootNodes.Clear();
        AllFileNodes.Clear();

        var uncheckedSet = savedState is not null
            ? new HashSet<string>(savedState.UncheckedRelativePaths, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var folderMap = new Dictionary<string, FileTreeNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in scan.Files)
        {
            var parts = entry.RelativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            FileTreeNode? parent = null;
            string currentPath = "";

            for (int i = 0; i < parts.Length - 1; i++)
            {
                currentPath = string.IsNullOrEmpty(currentPath) ? parts[i] : $"{currentPath}/{parts[i]}";
                if (!folderMap.TryGetValue(currentPath, out var folderNode))
                {
                    folderNode = new FileTreeNode
                    {
                        Name = parts[i],
                        RelativePath = currentPath,
                        IsFolder = true,
                        Parent = parent
                    };
                    folderMap[currentPath] = folderNode;
                    if (parent is null) RootNodes.Add(folderNode);
                    else parent.Children.Add(folderNode);
                }
                parent = folderNode;
            }

            bool isChecked = entry.IsIncludedByDefault && !uncheckedSet.Contains(entry.RelativePath);
            var fileNode = new FileTreeNode
            {
                Name = parts[^1],
                RelativePath = entry.RelativePath,
                IsFolder = false,
                Entry = entry,
                Parent = parent,
                Tokens = entry.DisplayTokens,
                IsChecked = isChecked
            };

            AllFileNodes.Add(fileNode);
            if (parent is null) RootNodes.Add(fileNode);
            else parent.Children.Add(fileNode);
        }

        // Bottom-up folder rollup
        foreach (var folder in folderMap.Values.OrderByDescending(f => f.RelativePath.Length))
        {
            folder.RecalculateFromChildren();
        }

        ApplyTreeFilters();
    }

    private void ApplyTreeFilters()
    {
        var q = SearchQuery.Trim();
        foreach (var node in AllFileNodes)
        {
            bool visible = true;
            if (!_showIgnored && node.IsIgnored)
                visible = false;
            if (visible && _filterGitChanged && !node.IsGitChanged)
                visible = false;
            if (visible && !string.IsNullOrEmpty(q))
            {
                visible = MatchesFilter(node.RelativePath, q);
            }
            node.IsVisible = visible;
        }
    }

    private static bool MatchesFilter(string relativePath, string query)
    {
        if (query.Contains('*') || query.Contains('?'))
            return IgnoreRuleEngine.MatchesAnyGlob(relativePath, [query]);

        if (relativePath.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;

        // Simple fuzzy subsequence match on filename
        var fileName = Path.GetFileName(relativePath);
        int qi = 0;
        for (int i = 0; i < fileName.Length && qi < query.Length; i++)
        {
            if (char.ToLowerInvariant(fileName[i]) == char.ToLowerInvariant(query[qi]))
                qi++;
        }
        return qi == query.Length;
    }

    private void ApplyPreset(string presetName)
    {
        var opts = new PackOptions();
        if (!PresetRegistry.TryApply(presetName, opts, _globalConfig))
            return;

        IncludeDirectoryTree = opts.IncludeDirectoryTree;
        ElevateReadme = opts.ElevateReadme;
        LineNumbers = opts.LineNumbers;
        if (opts.UseGitDiff) FilterGitChanged = true;

        if (opts.Includes.Count > 0)
        {
            foreach (var node in AllFileNodes)
            {
                bool match = IgnoreRuleEngine.MatchesAnyGlob(node.RelativePath, opts.Includes);
                node.SetCheckedRecursive(match && !node.IsSecret && !node.IsIgnored);
            }
            RefreshAggregates();
        }
    }

    private void StartAccurateTokenization(DispatcherQueue dispatcher)
    {
        _tokenCts?.Cancel();
        _tokenCts = new CancellationTokenSource();
        var ct = _tokenCts.Token;
        var candidates = AllFileNodes.Where(n => !n.IsIgnored && n.Entry is { IsBinary: false }).ToList();

        _ = Task.Run(async () =>
        {
            foreach (var node in candidates)
            {
                if (ct.IsCancellationRequested || node.Entry is null)
                    break;

                try
                {
                    int exact = await _accurateCounter.CountFileTokensAsync(node.Entry.Path, ct);
                    dispatcher.TryEnqueue(() =>
                    {
                        node.Tokens = exact;
                        node.Parent?.RecalculateFromChildren();
                        RefreshAggregates();
                    });
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // Keep Tier 1 estimate on unreadable file
                }
            }
        }, ct);
    }

    private PackOptions BuildCurrentPackOptions(List<string> paths)
    {
        return new PackOptions
        {
            Paths = paths,
            Format = IsXmlFormat ? OutputFormat.Xml : OutputFormat.Markdown,
            IncludeDirectoryTree = IncludeDirectoryTree,
            ElevateReadme = ElevateReadme,
            LineNumbers = LineNumbers,
            AllowSecrets = !SkipSecrets,
            MaxFileSizeBytes = _globalConfig.DefaultMaxFileSizeBytes,
            MaxFileLines = _globalConfig.DefaultMaxFileLines,
            ExtraSecretPatterns = [.. _globalConfig.ExtraSecretPatterns]
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
