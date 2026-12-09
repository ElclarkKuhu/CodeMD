using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CodeMD.Core.Models;

namespace CodeMD.Cli;

internal static class AppBridge
{
    public static string? FindAppExecutable()
    {
        var baseDir = AppContext.BaseDirectory;
        var sibling = Path.Combine(baseDir, "CodeMD.App.exe");
        if (File.Exists(sibling))
            return sibling;

        var parentSibling = Path.GetFullPath(Path.Combine(baseDir, "..", "CodeMD.App", "CodeMD.App.exe"));
        return File.Exists(parentSibling) ? parentSibling : null;
    }

    public static int LaunchQuickPicker(string[] rawArgs)
    {
        var exe = FindAppExecutable();
        if (exe is null)
        {
            Console.Error.WriteLine("CodeMD.App.exe was not found next to codemd.exe.");
            return 1;
        }

        var filteredArgs = rawArgs.Where(a => !a.Equals("--ui", StringComparison.OrdinalIgnoreCase));
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = true
        };
        foreach (var arg in filteredArgs)
        {
            psi.ArgumentList.Add(arg);
        }

        Process.Start(psi);
        return 0;
    }

    public static void DispatchToast(PackResult result, PackOptions options)
    {
        try
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "CodeMD");
            Directory.CreateDirectory(tempDir);
            CleanupOldTempFiles(tempDir);

            string ext = options.Format == OutputFormat.Xml ? ".xml" : ".md";
            string id = Guid.NewGuid().ToString("N");
            string payloadPath = Path.Combine(tempDir, $"payload_{id}{ext}");
            string manifestPath = Path.Combine(tempDir, $"toast_{id}.json");

            File.WriteAllText(payloadPath, result.Content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var largest = result.TopLargestFiles.FirstOrDefault();
            var manifest = new ToastPayloadManifest
            {
                RootName = result.RootName,
                FileCount = result.IncludedFileCount,
                TotalTokens = result.TotalTokens,
                LargestFileName = largest is not null ? Path.GetFileName(largest.RelativePath) : null,
                LargestFileTokens = largest?.Tokens ?? 0,
                PayloadTempFile = payloadPath,
                FormatExtension = ext,
                TargetPaths = options.Paths
            };

            var json = JsonSerializer.Serialize(manifest, CodeMdJsonContext.Default.ToastPayloadManifest);
            File.WriteAllText(manifestPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var appExe = FindAppExecutable();
            if (appExe is not null)
            {
                var psi = new ProcessStartInfo
                {
                    FileName = appExe,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("--toast-manifest");
                psi.ArgumentList.Add(manifestPath);
                Process.Start(psi);
            }
        }
        catch
        {
            // Toast notification is best-effort and must never fail a successful copy
        }
    }

    private static void CleanupOldTempFiles(string tempDir)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddHours(-24);
            foreach (var file in Directory.EnumerateFiles(tempDir))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch
        {
        }
    }
}
