using System.Text;

namespace CodeMD.Core.Formatting;

public static class TreeBuilder
{
    private sealed class Node(string name)
    {
        public string Name { get; } = name;
        public SortedDictionary<string, Node> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool IsFile { get; set; }
    }

    public static string BuildAsciiTree(string rootName, IEnumerable<string> relativePaths)
    {
        var root = new Node(rootName);

        foreach (var raw in relativePaths)
        {
            var parts = raw.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            var current = root;
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (!current.Children.TryGetValue(part, out var next))
                {
                    next = new Node(part);
                    current.Children[part] = next;
                }

                if (i == parts.Length - 1)
                {
                    next.IsFile = true;
                }

                current = next;
            }
        }

        var sb = new StringBuilder();
        sb.Append(root.Name).AppendLine("/");
        RenderChildren(root, "", sb);
        return sb.ToString().TrimEnd();
    }

    private static void RenderChildren(Node node, string indent, StringBuilder sb)
    {
        // Directories first, then files, alphabetically within each group
        var ordered = node.Children.Values
            .OrderBy(c => c.IsFile && c.Children.Count == 0 ? 1 : 0)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (int i = 0; i < ordered.Count; i++)
        {
            var child = ordered[i];
            bool isLast = i == ordered.Count - 1;
            bool isDir = !child.IsFile || child.Children.Count > 0;

            sb.Append(indent)
              .Append(isLast ? "└── " : "├── ")
              .Append(child.Name)
              .AppendLine(isDir ? "/" : string.Empty);

            if (child.Children.Count > 0)
            {
                RenderChildren(child, indent + (isLast ? "    " : "│   "), sb);
            }
        }
    }
}
