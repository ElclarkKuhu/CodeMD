using System.Text.Json;
using CodeMD.Core.Models;
using CodeMD.Core.Tokenization;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace CodeMD.App.Services;

public static class ToastService
{
    public static bool TryShowFromManifest(string manifestPath)
    {
        if (!File.Exists(manifestPath))
            return false;

        try
        {
            var json = File.ReadAllText(manifestPath);
            var manifest = JsonSerializer.Deserialize(json, CodeMdJsonContext.Default.ToastPayloadManifest);
            if (manifest is null)
                return false;

            var largestPart = !string.IsNullOrEmpty(manifest.LargestFileName)
                ? $" • Largest: {manifest.LargestFileName} ({TokenCounter.FormatTokenCount(manifest.LargestFileTokens)})"
                : string.Empty;

            var body = $"Copied {manifest.RootName} • {manifest.FileCount} files • ~{TokenCounter.FormatTokenCount(manifest.TotalTokens)} tokens{largestPart}";

            var builder = new AppNotificationBuilder()
                .AddText("CodeMD")
                .AddText(body)
                .AddButton(new AppNotificationButton("Open Picker")
                    .AddArgument("action", "openPicker")
                    .AddArgument("manifest", manifestPath))
                .AddButton(new AppNotificationButton($"Save as {manifest.FormatExtension}")
                    .AddArgument("action", "saveAs")
                    .AddArgument("manifest", manifestPath));

            AppNotificationManager.Default.Show(builder.BuildNotification());
            return true;
        }
        catch
        {
            return false;
        }
    }
}
