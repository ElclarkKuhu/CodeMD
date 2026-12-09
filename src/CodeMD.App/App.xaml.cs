using System.Text.Json;
using CodeMD.App.Services;
using CodeMD.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppNotifications;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace CodeMD.App;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        RegisterToastActivation();

        var cmdArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();

        // Headless toast dispatch mode invoked by codemd.exe --toast
        if (cmdArgs.Length >= 2 && cmdArgs[0].Equals("--toast-manifest", StringComparison.OrdinalIgnoreCase))
        {
            if (ToastService.TryShowFromManifest(cmdArgs[1]))
            {
                Exit();
                return;
            }
        }

        var targetPaths = ParseTargetPaths(cmdArgs);
        OpenPickerWindow(targetPaths);
    }

    private void RegisterToastActivation()
    {
        try
        {
            AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
            AppNotificationManager.Default.Register();
        }
        catch
        {
            // Running unpackaged without Sparse Package registration: skip AppNotification registration
        }
    }

    private void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        var action = args.Arguments.TryGetValue("action", out var act) ? act : "openPicker";
        var manifestPath = args.Arguments.TryGetValue("manifest", out var mp) ? mp : null;

        ToastPayloadManifest? manifest = null;
        if (!string.IsNullOrEmpty(manifestPath) && File.Exists(manifestPath))
        {
            try
            {
                manifest = JsonSerializer.Deserialize(
                    File.ReadAllText(manifestPath),
                    CodeMdJsonContext.Default.ToastPayloadManifest);
            }
            catch { }
        }

        if (action.Equals("saveAs", StringComparison.OrdinalIgnoreCase) && manifest is not null)
        {
            _ = SaveCachedPayloadAsync(manifest);
            return;
        }

        var targets = manifest?.TargetPaths ?? [];
        OpenPickerWindow(targets);
    }

    private void OpenPickerWindow(IReadOnlyList<string> targetPaths)
    {
        _window ??= new MainWindow();
        _window.LoadTargets(targetPaths);
        _window.Activate();
    }

    private async Task SaveCachedPayloadAsync(ToastPayloadManifest manifest)
    {
        if (!File.Exists(manifest.PayloadTempFile))
            return;

        _window ??= new MainWindow();
        var hwnd = WindowNative.GetWindowHandle(_window);
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"{manifest.RootName}{manifest.FormatExtension}"
        };
        picker.FileTypeChoices.Add(
            manifest.FormatExtension == ".xml" ? "XML Context" : "Markdown Context",
            [manifest.FormatExtension]);
        InitializeWithWindow.Initialize(picker, hwnd);

        var file = await picker.PickSaveFileAsync();
        if (file is not null)
        {
            File.Copy(manifest.PayloadTempFile, file.Path, overwrite: true);
        }
    }

    private static List<string> ParseTargetPaths(string[] args)
    {
        var paths = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--paths-file", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                var file = args[++i];
                if (File.Exists(file))
                {
                    foreach (var line in File.ReadLines(file))
                    {
                        var trimmed = line.Trim().Trim('"');
                        if (!string.IsNullOrEmpty(trimmed))
                            paths.Add(trimmed);
                    }
                }
            }
            else if (!args[i].StartsWith('-'))
            {
                paths.Add(args[i]);
            }
        }
        return paths;
    }
}
