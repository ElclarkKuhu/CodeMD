using Microsoft.ML.Tokenizers;

namespace CodeMD.Core.Tokenization;

public static class TokenCounter
{
    /// <summary>
    /// Tier 1 (Instant): fast bytes / 4 estimate with zero I/O or tokenizer startup cost.
    /// </summary>
    public static int EstimateFromBytes(long sizeBytes)
    {
        if (sizeBytes <= 0) return 0;
        return (int)Math.Max(1, (sizeBytes + 3) / 4);
    }

    public static int EstimateFromText(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        return Math.Max(1, (text.Length + 3) / 4);
    }

    public static string FormatTokenCount(int tokens)
    {
        if (tokens < 1000) return tokens.ToString();
        if (tokens < 100_000) return $"{tokens / 1000.0:F1}k";
        return $"{tokens / 1000.0:F0}k";
    }
}

/// <summary>
/// Tier 2 (Accurate Async): wraps Microsoft.ML.Tokenizers (o200k_base / cl100k_base) lazily.
/// </summary>
public sealed class AccurateTokenCounter
{
    private readonly Lazy<Tokenizer?> _tokenizer;

    public AccurateTokenCounter(string encodingName = "o200k_base")
    {
        EncodingName = encodingName;
        _tokenizer = new Lazy<Tokenizer?>(() =>
        {
            try
            {
                return TiktokenTokenizer.CreateForEncoding(encodingName);
            }
            catch
            {
                // Graceful fallback if tokenizer data package isn't bundled in AOT CLI
                return null;
            }
        }, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public string EncodingName { get; }
    public bool IsAccurateAvailable => _tokenizer.Value is not null;

    public int CountTokens(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        var tok = _tokenizer.Value;
        return tok is not null
            ? tok.CountTokens(text)
            : TokenCounter.EstimateFromText(text);
    }

    public Task<int> CountFileTokensAsync(string filePath, CancellationToken cancellationToken = default)
    {
        return Task.Run(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
            return CountTokens(content);
        }, cancellationToken);
    }
}
