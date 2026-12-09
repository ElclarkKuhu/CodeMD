using System.Text;

namespace CodeMD.Core.Content;

public sealed record ReadFileResult(
    bool Success,
    bool IsBinary,
    bool WasTruncated,
    string Content,
    int LineCount,
    string? SkipReason = null);

public static class ContentReader
{
    private const int BinaryCheckBytes = 8192;

    public static bool IsLikelyBinary(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Span<byte> header = stackalloc byte[4];
            int headerRead = fs.Read(header);
            if (headerRead == 0)
                return false;

            // Detect BOMs BEFORE running the 8 KB null-byte binary check
            if (DetectBom(header[..headerRead]) is not null)
                return false;

            fs.Position = 0;
            var buffer = new byte[BinaryCheckBytes];
            int read = fs.Read(buffer, 0, buffer.Length);
            for (int i = 0; i < read; i++)
            {
                if (buffer[i] == 0)
                    return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    public static ReadFileResult ReadNormalized(
        string filePath,
        long maxFileSizeBytes,
        int maxFileLines,
        bool normalizeLineEndings = true)
    {
        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists)
                return new ReadFileResult(false, false, false, string.Empty, 0, "File not found");

            if (info.Length > maxFileSizeBytes)
            {
                return new ReadFileResult(
                    false,
                    false,
                    false,
                    string.Empty,
                    0,
                    $"Exceeds max file size ({FormatBytes(info.Length)} > {FormatBytes(maxFileSizeBytes)})");
            }

            var rawBytes = File.ReadAllBytes(filePath);
            if (rawBytes.Length == 0)
                return new ReadFileResult(true, false, false, string.Empty, 0);

            var bomEncoding = DetectBom(rawBytes.AsSpan(0, Math.Min(4, rawBytes.Length)));
            if (bomEncoding is null)
            {
                int checkLen = Math.Min(rawBytes.Length, BinaryCheckBytes);
                for (int i = 0; i < checkLen; i++)
                {
                    if (rawBytes[i] == 0)
                        return new ReadFileResult(false, true, false, string.Empty, 0, "Binary file detected");
                }
            }

            string decoded = DecodeToUtf8String(rawBytes, bomEncoding);

            if (normalizeLineEndings)
            {
                decoded = decoded.Replace("\r\n", "\n").Replace('\r', '\n');
            }

            var lines = decoded.Split('\n');
            if (lines.Length > maxFileLines)
            {
                return new ReadFileResult(
                    false,
                    false,
                    true,
                    string.Empty,
                    lines.Length,
                    $"Exceeds max line limit ({lines.Length:N0} > {maxFileLines:N0} lines)");
            }

            return new ReadFileResult(true, false, false, decoded, lines.Length);
        }
        catch (Exception ex)
        {
            return new ReadFileResult(false, false, false, string.Empty, 0, $"Read error: {ex.Message}");
        }
    }

    private static (Encoding Encoding, int PreambleLength)? DetectBom(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 4)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
                return (Encoding.UTF32, 4);
            if (bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
                return (new UTF32Encoding(bigEndian: true, byteOrderMark: true), 4);
        }

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return (Encoding.UTF8, 3);

        if (bytes.Length >= 2)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                return (Encoding.Unicode, 2); // UTF-16 LE
            if (bytes[0] == 0xFE && bytes[1] == 0xFF)
                return (Encoding.BigEndianUnicode, 2); // UTF-16 BE
        }

        return null;
    }

    private static string DecodeToUtf8String(byte[] bytes, (Encoding Encoding, int PreambleLength)? bom)
    {
        if (bom is not null)
        {
            return bom.Value.Encoding.GetString(bytes, bom.Value.PreambleLength, bytes.Length - bom.Value.PreambleLength);
        }

        // Strict UTF-8 first, fall back to UTF-8 with replacement character
        var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        try
        {
            return strictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.UTF8.GetString(bytes);
        }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }
}
