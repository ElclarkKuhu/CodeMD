using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodeMD.Core.Discovery;
using CodeMD.Core.Models;

namespace CodeMD.Core.Config;

public sealed class ConfigStore
{
    public string ConfigFilePath { get; }
    public string StateFilePath { get; }

    public ConfigStore(string? roamingDir = null, string? localDir = null)
    {
        var appData = roamingDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CodeMD");
        var localAppData = localDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodeMD");

        ConfigFilePath = Path.Combine(appData, "config.json");
        StateFilePath = Path.Combine(localAppData, "state.json");
    }

    public GlobalConfig LoadGlobalConfig()
    {
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                var json = File.ReadAllText(ConfigFilePath);
                var loaded = JsonSerializer.Deserialize(json, CodeMdJsonContext.Default.GlobalConfig);
                if (loaded is not null)
                    return loaded;
            }
        }
        catch
        {
            // Return defaults if config is corrupted
        }

        return new GlobalConfig();
    }

    public void SaveGlobalConfig(GlobalConfig config)
    {
        var json = JsonSerializer.Serialize(config, CodeMdJsonContext.Default.GlobalConfig);
        WriteAtomically(ConfigFilePath, json);
    }

    public ProjectState? LoadProjectState(string rootPath)
    {
        var hash = ComputeRootHash(rootPath);
        var store = LoadStateStore();
        return store.Projects.TryGetValue(hash, out var state) ? state : null;
    }

    public void SaveProjectState(string rootPath, ProjectState state)
    {
        var hash = ComputeRootHash(rootPath);
        var store = LoadStateStore();
        state.RootPath = FilesystemSafety.GetCanonicalPath(rootPath);
        state.UpdatedUtc = DateTimeOffset.UtcNow;
        store.Projects[hash] = state;

        var json = JsonSerializer.Serialize(store, CodeMdJsonContext.Default.StateStoreFile);
        WriteAtomically(StateFilePath, json);
    }

    public static string ComputeRootHash(string rootPath)
    {
        var normalized = FilesystemSafety.GetCanonicalPath(rootPath);
        if (OperatingSystem.IsWindows())
            normalized = normalized.ToLowerInvariant();

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes)[..16];
    }

    private StateStoreFile LoadStateStore()
    {
        try
        {
            if (File.Exists(StateFilePath))
            {
                var json = File.ReadAllText(StateFilePath);
                var loaded = JsonSerializer.Deserialize(json, CodeMdJsonContext.Default.StateStoreFile);
                if (loaded is not null)
                    return loaded;
            }
        }
        catch
        {
            // Ignore corrupt state file
        }

        return new StateStoreFile();
    }

    private static void WriteAtomically(string path, string content)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(tempPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, path, overwrite: true);
    }
}
