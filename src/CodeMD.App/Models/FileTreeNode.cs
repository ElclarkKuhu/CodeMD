using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using CodeMD.Core.Models;
using CodeMD.Core.Tokenization;

namespace CodeMD.App.Models;

public sealed class FileTreeNode : INotifyPropertyChanged
{
    private bool? _isChecked = true;
    private int _tokens;
    private bool _isVisible = true;
    private bool _isExpanded = true;

    public string Name { get; init; } = "";
    public string RelativePath { get; init; } = "";
    public bool IsFolder { get; init; }
    public FileEntry? Entry { get; init; }
    public FileTreeNode? Parent { get; set; }
    public ObservableCollection<FileTreeNode> Children { get; } = [];

    public bool IsSecret => Entry?.IsSecret == true;
    public bool IsGitChanged => Entry?.IsGitChanged == true;
    public bool IsIgnored => Entry is not null &&
        (Entry.Status is FileStatus.ExcludedByIgnore or FileStatus.ExcludedByFilter or FileStatus.SkippedBinary or FileStatus.SkippedTooLarge);

    public bool IsHeavy => !IsFolder && Tokens > 10_000;
    public string TokenDisplay => Tokens > 0 ? TokenCounter.FormatTokenCount(Tokens) : "";

    public int Tokens
    {
        get => _tokens;
        set
        {
            if (_tokens == value) return;
            _tokens = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TokenDisplay));
            OnPropertyChanged(nameof(IsHeavy));
        }
    }

    public bool? IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;
            _isChecked = value;
            OnPropertyChanged();
        }
    }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value) return;
            _isVisible = value;
            OnPropertyChanged();
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
        }
    }

    public void SetCheckedRecursive(bool isChecked)
    {
        IsChecked = isChecked;
        foreach (var child in Children)
        {
            child.SetCheckedRecursive(isChecked);
        }
        Parent?.RecalculateFromChildren();
    }

    public void RecalculateFromChildren()
    {
        if (!IsFolder || Children.Count == 0)
            return;

        int checkedCount = 0;
        int uncheckedCount = 0;
        int rollupTokens = 0;

        foreach (var child in Children)
        {
            if (child.IsChecked == true)
            {
                checkedCount++;
                rollupTokens += child.Tokens;
            }
            else if (child.IsChecked == false)
            {
                uncheckedCount++;
            }
            else
            {
                rollupTokens += child.Tokens;
            }
        }

        IsChecked = checkedCount == Children.Count
            ? true
            : uncheckedCount == Children.Count
                ? false
                : null;

        Tokens = rollupTokens;
        Parent?.RecalculateFromChildren();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
