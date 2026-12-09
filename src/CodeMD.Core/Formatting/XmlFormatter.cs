using System.Security;
using System.Text;
using CodeMD.Core.Content;
using CodeMD.Core.Models;

namespace CodeMD.Core.Formatting;

public static class XmlFormatter
{
    public static string Format(
        string rootName,
        string asciiTree,
        IReadOnlyList<(FileEntry Entry, ReadFileResult Read, int Tokens)> files,
        int totalTokens,
        PackOptions options)
    {
        if (options.TreeOnly)
        {
            return $"<directory_tree>\n{EscapeCData(asciiTree)}\n</directory_tree>\n";
        }

        var sb = new StringBuilder(capacity: 32 * 1024);
        sb.Append("<project name=\"")
          .Append(EscapeAttr(rootName))
          .Append("\" files=\"")
          .Append(files.Count(f => f.Read.Success))
          .Append("\" tokens=\"")
          .Append(totalTokens)
          .AppendLine("\">");

        if (options.IncludeDirectoryTree)
        {
            sb.AppendLine("  <directory_tree><![CDATA[");
            sb.AppendLine(EscapeCData(asciiTree));
            sb.AppendLine("  ]]></directory_tree>");
        }

        foreach (var (entry, read, tokens) in files)
        {
            if (!read.Success)
            {
                sb.Append("  <file path=\"")
                  .Append(EscapeAttr(entry.RelativePath))
                  .Append("\" skipped=\"true\" reason=\"")
                  .Append(EscapeAttr(read.SkipReason ?? "Skipped"))
                  .AppendLine("\" />");
                continue;
            }

            string body = options.LineNumbers
                ? MarkdownFormatter.AddLineNumbers(read.Content)
                : read.Content;

            sb.Append("  <file path=\"")
              .Append(EscapeAttr(entry.RelativePath))
              .Append("\" tokens=\"")
              .Append(tokens)
              .AppendLine("\"><![CDATA[");
            sb.Append(EscapeCData(body));
            if (!body.EndsWith('\n'))
                sb.AppendLine();
            sb.AppendLine("  ]]></file>");
        }

        sb.AppendLine("</project>");
        return sb.ToString();
    }

    public static string EscapeCData(string text)
    {
        // Prevent premature CDATA termination if source contains ]]>
        return text.Replace("]]>", "]]]]><![CDATA[>");
    }

    private static string EscapeAttr(string value)
    {
        return SecurityElement.Escape(value) ?? value;
    }
}
