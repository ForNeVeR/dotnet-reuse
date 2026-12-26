// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

using System.Text.RegularExpressions;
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
        if (path.FileName == "Dockerfile") return new DockerfileCommenter();

        return path.GetExtensionWithoutDot() switch
        {
            "conf" => new HashCommenter(),
            "cs" => new CPlusPlusStyleCommenter(),
            "csproj" => new XmlCommenter(),
            "css" => new CStyleCommenter(),
            "dockerfile" => new DockerfileCommenter(),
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
            "md" => new MarkdownCommenter(),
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

    /// <summary>
    /// Returns the length of the prolog: the beginning of the file that has a special meaning, and thus has to stay
    /// before the header.
    /// </summary>
    protected virtual int GetPrologLength(string content) => 0;

    /// <summary>Replaces the existing header, if any, preserving the file's prolog.</summary>
    public virtual string UpdateHeader(
        string currentContent,
        IEnumerable<CopyrightNotice> copyrightNotices,
        IEnumerable<string> licenseIdentifiers)
    {
        var position = GetPrologLength(currentContent);
        if (position > 0) position = FindHeader(currentContent, position) ?? position;
        return UpdateHeaderAt(currentContent, position, copyrightNotices, licenseIdentifiers);
    }

    /// <summary>
    /// Writes the header at the <paramref name="position"/>, replacing the existing header, if there's any at this
    /// position.
    /// </summary>
    public string UpdateHeaderAt(
        string currentContent,
        int position,
        IEnumerable<CopyrightNotice> copyrightNotices,
        IEnumerable<string> licenseIdentifiers)
    {
        var prolog = currentContent[..position];
        if (prolog != "" && !prolog.EndsWith('\n')) prolog += "\n";
        return prolog
               + GenerateHeader(copyrightNotices, licenseIdentifiers)
               + RemoveHeader(currentContent[position..]);
    }

    /// <summary>
    /// Finds an existing header that is separated from the <paramref name="start"/> position by nothing but empty
    /// lines.
    /// </summary>
    /// <returns>The position of the header's first line, or <c>null</c> if there's no header.</returns>
    public int? FindHeader(string content, int start)
    {
        int? headerStart = null;
        var emptyCommentLine = LinePrefix.TrimEnd();
        for (var position = start; position < content.Length; position = GetNextLineStart(content, position))
        {
            var line = content[position..GetNextLineStart(content, position)].TrimEnd();
            if (headerStart == null && line == "") continue;

            headerStart ??= position;
            if (IsMetadataLine(line)) return line.StartsWith(emptyCommentLine, StringComparison.Ordinal) ? headerStart : null;
            if (line != emptyCommentLine && line != CommentStartLine) return null;
        }

        return null;
    }

    protected static int GetNextLineStart(string content, int position)
    {
        var newLine = content.IndexOf('\n', position);
        return newLine == -1 ? content.Length : newLine + 1;
    }

    protected static int GetShebangLength(string content) =>
        content.StartsWith("#!", StringComparison.Ordinal) ? GetNextLineStart(content, 0) : 0;

    private static bool IsMetadataLine(string line) =>
        CopyrightNotice.ContainsCopyrightNotice(line) || line.Contains("SPDX-License-Identifier:");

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
                    if (IsMetadataLine(line))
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
    protected override int GetPrologLength(string content) => GetShebangLength(content);
}

internal class HashCommenter : CommenterBase
{
    protected override string LinePrefix => "# ";
    protected override int GetPrologLength(string content) => GetShebangLength(content);
}

internal class DockerfileCommenter : HashCommenter
{
    // Docker only recognizes these directives before any other comment, see
    // https://docs.docker.com/reference/dockerfile/#parser-directives
    private static readonly Regex ParserDirective = new(
        @"^#\s*(syntax|escape|check)\s*=",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    protected override int GetPrologLength(string content)
    {
        var position = base.GetPrologLength(content);
        while (position < content.Length)
        {
            var nextLine = GetNextLineStart(content, position);
            if (!ParserDirective.IsMatch(content[position..nextLine])) break;
            position = nextLine;
        }

        return position;
    }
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

    protected override int GetPrologLength(string content)
    {
        const string declarationStart = "<?xml";
        const string declarationEnd = "?>";

        // The whitespace check is to skip other processing instructions, such as <?xml-stylesheet ?>.
        if (!content.StartsWith(declarationStart, StringComparison.Ordinal)
            || content.Length == declarationStart.Length
            || !char.IsWhiteSpace(content[declarationStart.Length])) return 0;

        var end = content.IndexOf(declarationEnd, StringComparison.Ordinal);
        if (end == -1) return 0;
        end += declarationEnd.Length;

        var nextLine = GetNextLineStart(content, end);
        return string.IsNullOrWhiteSpace(content[end..nextLine]) ? nextLine : end;
    }
}

internal class MarkdownCommenter : XmlCommenter
{
    public override string UpdateHeader(
        string currentContent,
        IEnumerable<CopyrightNotice> copyrightNotices,
        IEnumerable<string> licenseIdentifiers)
    {
        // Some tools store the header in YAML comments at the start of the front matter. If so, update it there.
        if (GetPrologLength(currentContent) > 0)
        {
            var yamlCommenter = new HashCommenter();
            if (yamlCommenter.FindHeader(currentContent, GetNextLineStart(currentContent, 0)) is { } position)
                return yamlCommenter.UpdateHeaderAt(currentContent, position, copyrightNotices, licenseIdentifiers);
        }

        return base.UpdateHeader(currentContent, copyrightNotices, licenseIdentifiers);
    }

    /// <summary>Returns the length of the YAML front matter, including the delimiters.</summary>
    protected override int GetPrologLength(string content)
    {
        var position = GetNextLineStart(content, 0);
        if (content[..position].TrimEnd() != "---") return 0;

        while (position < content.Length)
        {
            var nextLine = GetNextLineStart(content, position);
            if (content[position..nextLine].TrimEnd() is "---" or "...") return nextLine;
            position = nextLine;
        }

        return 0; // no closing delimiter, so this is not a front matter
    }
}
// REUSE-IgnoreEnd
