using System.Text.RegularExpressions;

namespace CodeMD.Core.Discovery;

public sealed partial class SecretScanner
{
    private static readonly string[] DefaultSecretFilenamePatterns =
    [
        ".env",
        ".env.*",
        "*.pem",
        "*.key",
        "*.pfx",
        "*.p12",
        "id_rsa*",
        "id_ed25519*",
        "id_ecdsa*",
        "*credentials*.json",
        "*secrets*.json",
        "*.kdbx",
        ".npmrc",
        ".pypirc"
    ];

    private readonly List<string> _filenamePatterns;

    public SecretScanner(IEnumerable<string>? extraPatterns = null)
    {
        _filenamePatterns = [.. DefaultSecretFilenamePatterns];
        if (extraPatterns is not null)
        {
            _filenamePatterns.AddRange(extraPatterns.Where(p => !string.IsNullOrWhiteSpace(p)));
        }
    }

    public (bool IsSecret, string? Reason) Inspect(string fullPath, string relativePath, bool scanContent)
    {
        var fileName = Path.GetFileName(relativePath);

        // Allow well-known example/template env files
        if (fileName.EndsWith(".example", StringComparison.OrdinalIgnoreCase) ||
            fileName.EndsWith(".sample", StringComparison.OrdinalIgnoreCase) ||
            fileName.EndsWith(".template", StringComparison.OrdinalIgnoreCase))
        {
            return (false, null);
        }

        if (IgnoreRuleEngine.MatchesAnyGlob(fileName, _filenamePatterns) ||
            IgnoreRuleEngine.MatchesAnyGlob(relativePath, _filenamePatterns))
        {
            return (true, $"Sensitive filename pattern ({fileName})");
        }

        if (!scanContent)
            return (false, null);

        try
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists || info.Length == 0 || info.Length > 512 * 1024)
                return (false, null);

            // Fast head scan (first 32 KB)
            using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            int toRead = (int)Math.Min(info.Length, 32 * 1024);
            var buffer = new byte[toRead];
            int read = fs.Read(buffer, 0, toRead);
            if (read <= 0)
                return (false, null);

            // Skip obvious binary files
            int checkLen = Math.Min(read, 4096);
            for (int i = 0; i < checkLen; i++)
            {
                if (buffer[i] == 0)
                    return (false, null);
            }

            var text = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
            var match = SecretPrefixRegex().Match(text);
            if (match.Success)
            {
                var matchedToken = match.Groups["prefix"].Value;
                return (true, $"Detected potential secret ({matchedToken}...)");
            }
        }
        catch
        {
            // Never fail a scan due to secret content inspection error
        }

        return (false, null);
    }

    [GeneratedRegex(
        @"(?:^|[\s""'=:,(])(?<prefix>sk-[A-Za-z0-9_-]{16,}|ghp_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|AKIA[0-9A-Z]{16}|xox[baprs]-[A-Za-z0-9-]{10,}|AIza[0-9A-Za-z\-_]{35}|-----BEGIN\s+(?:[A-Z0-9]+\s+)?PRIVATE KEY-----)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant)]
    private static partial Regex SecretPrefixRegex();
}
