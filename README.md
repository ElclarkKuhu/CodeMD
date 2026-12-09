# CodeMD

CodeMD is a Windows 11 tool that turns selected source files into a structured context bundle for use with large language models. It includes a command-line interface, a WinUI file picker, and a Windows Explorer context-menu integration.

## Features

- Pack files as Markdown or XML, with optional line numbers and directory trees.
- Filter files using Git status, `.gitignore`, `.codeignore`, include/exclude patterns, and presets.
- Detect common secret patterns and skip oversized files.
- Estimate token counts and view bundle statistics.
- Copy output to the clipboard, write it to a file, or stream it to standard output.
- Use the native Windows 11 Explorer context menu or the Quick Picker.

## Requirements

- Windows 11 (Windows 10 version 2004 / build 19041 or newer is the declared minimum for the app package).
- .NET 10 SDK.
- Visual Studio 2022 or newer / Build Tools with the **Desktop development with C++** workload and a Windows 10/11 SDK.
- Windows Developer Mode to register the locally built Sparse Package.

## Build and install locally

Run the core tests:

```powershell
dotnet test tests\CodeMD.Core.Tests\CodeMD.Core.Tests.csproj
```

Build the CLI, Quick Picker, and Explorer extension, then create and register the local Sparse Package:

```powershell
pwsh -File scripts\build-and-register.ps1 -Configuration Release
```

The script writes build output under `dist\Release`, creates a local development signing certificate if needed, signs the package with it, and registers the package for the current user. This is a development setup, not a production-signed installer. The script's `-SkipRegister` switch builds the binaries without registering the package.

## CLI usage

```powershell
# Pack the current directory to code.md
codemd

# Copy XML output to the clipboard
codemd . --copy --format xml

# Pack working-tree changes relative to main and print statistics
codemd --git-diff main --stats

# Open the Quick Picker for the current directory
codemd . --ui
```

Run `codemd --help` for the full list of options. The CLI supports Markdown and XML output, presets, include/exclude globs, staged or changed Git files, size and line limits, and newline-delimited path lists.

## Privacy

CodeMD processes the files you select on your device and creates output for you to save, copy, or send. It does not submit your source files to an AI service. Sharing the generated context with an AI provider is your choice and is subject to that provider's terms and privacy practices. Secret detection is a safeguard, not a guarantee; review generated output before sharing it.

## AI build disclosure

Generative AI tools assisted in developing CodeMD. The code has not yet undergone a complete human review. Review and test it before production use or relying on its output. CodeMD does not bundle an AI model or use generative AI at runtime.

## License

CodeMD is licensed under the [MIT License](LICENSE).
