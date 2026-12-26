// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

using TruePath;

namespace FVNever.Reuse.Commenters;

// REUSE-IgnoreStart
internal static class DefaultCommenters
{
    /// <summary>
    /// Determines whether the metadata for this file should be stored in a <c>.license</c> file by default, even though
    /// the file itself is a text one.
    /// </summary>
    public static bool ShouldUseLicenseFile(LocalPath path) => path.GetExtensionWithoutDot() switch
    {
        "json" => true, // doesn't support comments
        "slnx" => true, // supports comments, but they may disappear when a tool modifies the solution
        _ => false
    };

    public static ICommenter Guess(LocalPath path)
    {
        if (path.FileName == "Dockerfile") return new HashCommenter();

        return path.GetExtensionWithoutDot() switch
        {
            "conf" => new HashCommenter(),
            "cs" => new CPlusPlusStyleCommenter(),
            "csproj" => new XmlCommenter(),
            "css" => new CStyleCommenter(),
            "dockerfile" => new HashCommenter(),
            "dockerignore" => new HashCommenter(),
            "editorconfig" => new HashCommenter(),
            "env" => new HashCommenter(),
            "fs" => new CPlusPlusStyleCommenter(),
            "fsi" => new CPlusPlusStyleCommenter(),
            "fsproj" => new XmlCommenter(),
            "fsx" => new CPlusPlusStyleCommenter(),
            "gitignore" => new HashCommenter(),
            "html" => new XmlCommenter(),
            "js" => new CPlusPlusStyleCommenter(),
            "md" => new XmlCommenter(),
            "plugins" => new HashCommenter(), // https://www.playframework.com/documentation/2.3.4/ScalaPlugins
            "properties" => new HashCommenter(),
            "props" => new XmlCommenter(),
            "ps1" => new HashCommenter(),
            "py" => new HashCommenter(),
            "sbt" => new CPlusPlusStyleCommenter(),
            "scala" => new CPlusPlusStyleCommenter(),
            "sh" => new HashCommenter(),
            "sql" => new DoubleDashCommenter(),
            "svg" => new XmlCommenter(),
            "targets" => new XmlCommenter(),
            "toml" => new HashCommenter(),
            "ts" => new CPlusPlusStyleCommenter(),
            "xml" => new XmlCommenter(),
            "yaml" => new HashCommenter(),
            "yml" => new HashCommenter(),
            _ => new PlainTextCommenter()
        };
    }
}

internal abstract class CommenterBase : ICommenter
{
    protected virtual string? CommentStartLine => null;
    protected abstract string LinePrefix { get; }
    protected virtual string? CommentEndLine => null;

    public string GenerateHeader(
        IEnumerable<CopyrightNotice> copyrightNotices,
        IEnumerable<string> licenseIdentifiers)
    {
        return string.Join("\n", GenerateLines()) + "\n";

        IEnumerable<string> GenerateLines()
        {
            var hadAnyLine = false;
            var startLine = CommentStartLine;
            var hadCopyright = false;
            foreach (var copyrightNotice in copyrightNotices)
            {
                hadCopyright = true;
                if (!hadAnyLine && startLine != null) yield return startLine;
                yield return $"{LinePrefix}SPDX-FileCopyrightText: {copyrightNotice.FullText}";
                hadAnyLine = true;
            }

            if (hadCopyright) yield return LinePrefix.TrimEnd();

            foreach (var licenseIdentifier in licenseIdentifiers)
            {
                if (!hadAnyLine && startLine != null) yield return startLine;
                yield return $"{LinePrefix}SPDX-License-Identifier: {licenseIdentifier}";
                hadAnyLine = true;
            }

            if (hadAnyLine && CommentEndLine is {} endLine) yield return endLine;
        }
    }

    public string RemoveHeader(string currentContent)
    {
        var lines = currentContent.Split('\n');
        var hadFinalNewLine = currentContent.EndsWith('\n');
        return string.Join("\n", FilterLines()) + (hadFinalNewLine ? "\n" : "");

        IEnumerable<string> FilterLines()
        {
            var startLine = CommentStartLine?.TrimEnd();
            var endLine = CommentEndLine?.TrimEnd();
            var spaceBuffer = new List<string>();

            var blockEnded = false;
            foreach (var line in lines)
            {
                if (!blockEnded)
                {
                    if (CopyrightNotice.ContainsCopyrightNotice(line)
                        || line.Contains("SPDX-License-Identifier:"))
                    {
                        spaceBuffer.Clear();
                        continue;
                    }

                    var trimmedLine = line.TrimEnd();
                    if (trimmedLine == LinePrefix.TrimEnd())
                    {
                        spaceBuffer.Add(line);
                        continue;
                    }

                    if ((startLine != null && trimmedLine == startLine)
                        || (endLine != null && trimmedLine == endLine)) continue;

                    // Otherwise, we encountered something not corresponding to the patterns, and thus the block ended.
                    blockEnded = true;

                    // Flush the space buffer, mostly to keep the newlines after the comment block:
                    foreach (var space in spaceBuffer)
                    {
                        yield return space;
                    }
                }

                yield return line;
            }
        }
    }
}

internal class PlainTextCommenter : CommenterBase
{
    protected override string LinePrefix => "";
}

internal class CPlusPlusStyleCommenter : CommenterBase
{
    protected override string LinePrefix => "// ";
}

internal class HashCommenter : CommenterBase
{
    protected override string LinePrefix => "# ";
}

internal class DoubleDashCommenter : CommenterBase
{
    protected override string LinePrefix => "-- ";
}

internal class CStyleCommenter : CommenterBase
{
    protected override string CommentStartLine => "/*";
    protected override string LinePrefix => "";
    protected override string CommentEndLine => "*/";
}

internal class XmlCommenter : CommenterBase
{
    protected override string CommentStartLine => "<!--";
    protected override string LinePrefix => "";
    protected override string CommentEndLine => "-->";
}
// REUSE-IgnoreEnd
