using CodeMD.App.Models;
using CodeMD.App.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace CodeMD.App;

public sealed partial class MainWindow : Window
{
    public QuickPickerViewModel ViewModel { get; } = new();

    public MainWindow()
    {
        InitializeComponent();
        ConfigureWindowChrome();
        RegisterKeyboardShortcuts();
    }

    public void LoadTargets(IReadOnlyList<string> paths)
    {
        ViewModel.LoadTargets(paths, DispatcherQueue);
    }

    private void ConfigureWindowChrome()
    {
        SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };

        var hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);

        const int width = 880;
        const int height = 560;
        appWindow.Resize(new SizeInt32(width, height));

        var displayArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);
        if (displayArea is not null)
        {
            var workArea = displayArea.WorkArea;
            int x = workArea.X + (workArea.Width - width) / 2;
            int y = workArea.Y + (workArea.Height - height) / 2;
            appWindow.Move(new PointInt32(x, y));
        }
    }

    private void RegisterKeyboardShortcuts()
    {
        if (Content is not FrameworkElement root)
            return;

        root.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape)
            {
                ViewModel.PersistState();
                Close();
            }
            else if (e.Key == VirtualKey.F &&
                     Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                         .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
            {
                SearchBox.Focus(FocusState.Keyboard);
                SearchBox.SelectAll();
                e.Handled = true;
            }
        };
    }

    private void NodeCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox cb && cb.Tag is FileTreeNode node)
        {
            bool next = cb.IsChecked == true;
            node.SetCheckedRecursive(next);
            ViewModel.RefreshAggregates();
        }
    }

    private void UncheckHeavy_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.UncheckHeavyFiles(10_000);
    }

    private void SkipHeavy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is FileTreeNode node)
        {
            ViewModel.SkipSingleFile(node);
        }
    }

    private void SaveCodeIgnore_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SaveExclusionsToCodeIgnore();
    }

    private void CopyAndClose_Click(object sender, RoutedEventArgs e)
    {
        var packed = ViewModel.PackSelected();
        var dataPackage = new DataPackage();
        dataPackage.SetText(packed.Content);
        Clipboard.SetContent(dataPackage);
        Clipboard.Flush();
        Close();
    }

    private async void SaveFile_Click(object sender, RoutedEventArgs e)
    {
        var packed = ViewModel.PackSelected();
        var ext = ViewModel.IsXmlFormat ? ".xml" : ".md";

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"{packed.RootName}{ext}"
        };
        picker.FileTypeChoices.Add(ViewModel.IsXmlFormat ? "XML Context" : "Markdown Context", [ext]);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var file = await picker.PickSaveFileAsync();
        if (file is not null)
        {
            await File.WriteAllTextAsync(file.Path, packed.Content);
            Close();
        }
    }

    private void RootGrid_DragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.StorageItems)
            ? DataPackageOperation.Copy
            : DataPackageOperation.None;
    }

    private async void RootGrid_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        var items = await e.DataView.GetStorageItemsAsync();
        var paths = items.Select(i => i.Path).Where(p => !string.IsNullOrEmpty(p)).ToList();
        if (paths.Count > 0)
        {
            ViewModel.AddDroppedPaths(paths, DispatcherQueue);
        }
    }
}
