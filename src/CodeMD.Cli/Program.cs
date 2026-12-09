using System.Text;
using CodeMD.Cli;
using CodeMD.Core.Config;
using CodeMD.Core.Formatting;
using CodeMD.Core.Models;
using CodeMD.Core.Tokenization;

var configStore = new ConfigStore();
var globalConfig = configStore.LoadGlobalConfig();

var (cli, parseError) = CliArguments.Parse(args, globalConfig);
if (parseError is not null || cli is null)
{
    Console.Error.WriteLine($"Error: {parseError}");
    return 2;
}

if (cli.ShowHelp)
{
    Console.WriteLine(CliArguments.HelpText);
    return 0;
}

if (cli.ShowVersion)
{
    Console.WriteLine("codemd 2.0.0 (.NET 10 Native AOT)");
    return 0;
}

if (cli.LaunchUi)
{
    return AppBridge.LaunchQuickPicker(args);
}

var options = cli.PackOptions;
if (!string.IsNullOrWhiteSpace(options.Preset))
{
    if (!PresetRegistry.TryApply(options.Preset, options, globalConfig))
    {
        Console.Error.WriteLine($"Error: Unknown preset '{options.Preset}'.");
        return 2;
    }
}

// Determine output file path (defaults to code.md when neither -c nor --stdout is set)
string? outputFilePath = cli.ExplicitOutputPath;
if (outputFilePath is null && !cli.CopyToClipboard && !cli.WriteStdout)
{
    outputFilePath = options.Format == OutputFormat.Xml ? "code.xml" : "code.md";
}
options.OutputPath = outputFilePath;

try
{
    var packer = new ContextPacker();
    var result = packer.Pack(options);

    if (result.IncludedFileCount == 0)
    {
        Console.Error.WriteLine("No matching files found.");
        return 3;
    }

    if (cli.WriteStdout)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Write(result.Content);
    }

    if (cli.CopyToClipboard)
    {
        if (!Win32Clipboard.TrySetText(result.Content, out var clipErr))
        {
            Console.Error.WriteLine($"Clipboard error: {clipErr}");
            return 1;
        }
    }

    if (!string.IsNullOrWhiteSpace(outputFilePath))
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(outputFilePath));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(outputFilePath, result.Content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    if (cli.ShowToast)
    {
        AppBridge.DispatchToast(result, options);
    }

    if (cli.ShowStats || (!cli.WriteStdout && !cli.ShowToast))
    {
        var dest = cli.CopyToClipboard && outputFilePath is null
            ? "clipboard"
            : outputFilePath ?? "stdout";
        var writer = cli.WriteStdout ? Console.Error : Console.Out;
        writer.WriteLine($"Packed {result.RootName} -> {dest} | {result.IncludedFileCount} files | ~{TokenCounter.FormatTokenCount(result.TotalTokens)} tokens");

        if (cli.ShowStats && result.TopLargestFiles.Count > 0)
        {
            writer.WriteLine("Top 5 largest files:");
            foreach (var f in result.TopLargestFiles)
            {
                writer.WriteLine($"  {TokenCounter.FormatTokenCount(f.Tokens),6} tokens  {f.RelativePath}");
            }
        }
    }

    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Runtime error: {ex.Message}");
    return 1;
}
