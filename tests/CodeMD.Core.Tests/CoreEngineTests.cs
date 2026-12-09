using System.Text;
using CodeMD.Core.Config;
using CodeMD.Core.Content;
using CodeMD.Core.Discovery;
using CodeMD.Core.Formatting;
using CodeMD.Core.Models;
using Xunit;

namespace CodeMD.Core.Tests;

public sealed class CoreEngineTests
{
    [Fact]
    public void IgnoreRuleEngine_SupportsNegationGlobstarAnchoringAndDirOnly()
    {
        var engine = new IgnoreRuleEngine();
        engine.AddRulesFromLines([
            "*.log",
            "!important.log",
            "build/",
            "/root-only.txt",
            "docs/**/draft.md"
        ]);

        Assert.True(engine.IsIgnored("app.log", isDirectory: false));
        Assert.False(engine.IsIgnored("important.log", isDirectory: false));
        Assert.True(engine.IsIgnored("build/output.txt", isDirectory: false));
        Assert.True(engine.IsIgnored("root-only.txt", isDirectory: false));
        Assert.False(engine.IsIgnored("sub/root-only.txt", isDirectory: false));
        Assert.True(engine.IsIgnored("docs/a/b/draft.md", isDirectory: false));
    }

    [Fact]
    public void ContentReader_TranscodesUtf16LeBomToCleanUtf8AndNormalizesCrlf()
    {
        var temp = Path.GetTempFileName();
        try
        {
            var utf16 = Encoding.Unicode.GetPreamble()
                .Concat(Encoding.Unicode.GetBytes("line1\r\nline2\r\n"))
                .ToArray();
            File.WriteAllBytes(temp, utf16);

            Assert.False(ContentReader.IsLikelyBinary(temp));
            var result = ContentReader.ReadNormalized(temp, 1024 * 1024, 10_000, normalizeLineEndings: true);
            Assert.True(result.Success);
            Assert.Equal("line1\nline2\n", result.Content);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    [Fact]
    public void MarkdownFormatter_ComputesDynamicBacktickFence()
    {
        Assert.Equal("```", MarkdownFormatter.ComputeDynamicFence("plain code"));
        Assert.Equal("````", MarkdownFormatter.ComputeDynamicFence("```csharp\nvar x = 1;\n```"));
        Assert.Equal("`````", MarkdownFormatter.ComputeDynamicFence("````md\n```"));
    }

    [Fact]
    public void XmlFormatter_EscapesCDataTerminators()
    {
        var escaped = XmlFormatter.EscapeCData("var x = \"" + "]]>" + "\";");
        Assert.Equal("var x = \"" + "]]]]><![CDATA[>" + "\";", escaped);
    }

    [Fact]
    public void SecretScanner_FlagsSensitiveFilenamesAndPrefixes()
    {
        var tempDir = Directory.CreateTempSubdirectory("codemd_secret_test");
        try
        {
            var envFile = Path.Combine(tempDir.FullName, ".env");
            File.WriteAllText(envFile, "PORT=8080");

            var keyFile = Path.Combine(tempDir.FullName, "config.cs");
            File.WriteAllText(keyFile, "const string Key = \"sk-1234567890abcdefghij\";");

            var exampleFile = Path.Combine(tempDir.FullName, ".env.example");
            File.WriteAllText(exampleFile, "API_KEY=your_key_here");

            var scanner = new SecretScanner();
            Assert.True(scanner.Inspect(envFile, ".env", scanContent: true).IsSecret);
            Assert.True(scanner.Inspect(keyFile, "config.cs", scanContent: true).IsSecret);
            Assert.False(scanner.Inspect(exampleFile, ".env.example", scanContent: true).IsSecret);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void LanguageMapper_ResolvesExtensionsAndExactFilenames()
    {
        Assert.Equal("csharp", LanguageMapper.GetLanguageTag("src/Program.cs"));
        Assert.Equal("powershell", LanguageMapper.GetLanguageTag("scripts/build.ps1"));
        Assert.Equal("xml", LanguageMapper.GetLanguageTag("CodeMD.Core.csproj"));
        Assert.Equal("dockerfile", LanguageMapper.GetLanguageTag("Dockerfile"));
        Assert.Equal("cmake", LanguageMapper.GetLanguageTag("CMakeLists.txt"));
        Assert.Equal("bash", LanguageMapper.GetLanguageTag(".bashrc"));
    }

    [Fact]
    public void ConfigStore_PersistsProjectStateAtomically()
    {
        var tempDir = Directory.CreateTempSubdirectory("codemd_cfg_test");
        try
        {
            var store = new ConfigStore(tempDir.FullName, tempDir.FullName);
            store.SaveProjectState(tempDir.FullName, new ProjectState
            {
                LastPreset = "arch",
                Format = OutputFormat.Xml,
                LineNumbers = true,
                UncheckedRelativePaths = ["docs/big.sql"]
            });

            var loaded = store.LoadProjectState(tempDir.FullName);
            Assert.NotNull(loaded);
            Assert.Equal("arch", loaded.LastPreset);
            Assert.Equal(OutputFormat.Xml, loaded.Format);
            Assert.True(loaded.LineNumbers);
            Assert.Contains("docs/big.sql", loaded.UncheckedRelativePaths);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }
}
