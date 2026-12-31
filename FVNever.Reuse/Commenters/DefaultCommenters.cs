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

    /// <summary>Chooses a commenter by the file type.</summary>
    /// <returns>The commenter, or <c>null</c> if the file type is unknown.</returns>
    public static ICommenter? Guess(LocalPath path)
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
            "license" => new PlainTextCommenter(),
            "md" => new MarkdownCommenter(),
            "plugins" => new HashCommenter(), // https://www.playframework.com/documentation/2.3.4/ScalaPlugins
            "properties" => new HashCommenter(),
            "props" => new XmlCommenter(),
            "ps1" => new HashCommenter(),
            "py" => new PythonCommenter(),
            "sbt" => new CPlusPlusStyleCommenter(),
            "scala" => new CPlusPlusStyleCommenter(),
            "sh" => new HashCommenter(),
            "sql" => new DoubleDashCommenter(),
            "svg" => new XmlCommenter(),
            "targets" => new XmlCommenter(),
            "toml" => new HashCommenter(),
            "ts" => new CPlusPlusStyleCommenter(),
            "txt" => new PlainTextCommenter(),
            "xml" => new XmlCommenter(),
            "yaml" => new HashCommenter(),
            "yml" => new HashCommenter(),
            _ => null
        };
    }
}

internal abstract class CommenterBase : ICommenter
{
    protected virtual string? CommentStartLine => null;
    protected abstract string LinePrefix { get; }
    protected virtual string? CommentEndLine => null;

    /// <summary>
    /// Returns the length of the prolog, in characters: the beginning of the file that has a special meaning, and thus
    /// has to stay before the header.
    /// </summary>
    protected virtual int GetPrologLength(string content) => 0;

    /// <summary>Replaces the existing header, if any, preserving the file's prolog.</summary>
    public virtual string UpdateHeader(
        string currentContent,
        IEnumerable<CopyrightNotice> copyrightNotices,
        IEnumerable<string> licenseIdentifiers)
    {
        var position = GetPrologLength(currentContent);
        return UpdateHeaderAt(
            currentContent,
            FindHeader(currentContent, position) ?? position,
            copyrightNotices,
            licenseIdentifiers);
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
        var newLine = LineEndings.Detect(currentContent);
        var header = LineEndings.Convert(GenerateHeader(copyrightNotices, licenseIdentifiers), newLine);
        var prolog = currentContent[..position];
        if (header != "" && prolog != "" && !prolog.EndsWith('\n')) prolog += newLine;
        return prolog + header + RemoveHeader(currentContent[position..]);
    }

    /// <summary>
    /// Finds an existing header that is separated from the <paramref name="start"/> position by nothing but empty
    /// lines.
    /// </summary>
    /// <returns>The position after the empty lines, or <c>null</c> if there's no header.</returns>
    public int? FindHeader(string content, int start)
    {
        while (start < content.Length)
        {
            var nextLine = GetNextLineStart(content, start);
            if (!string.IsNullOrWhiteSpace(content[start..nextLine])) break;
            start = nextLine;
        }

        RemoveHeader(content[start..].Split('\n'), out var hasHeader);
        return hasHeader ? start : null;
    }

    protected static int GetNextLineStart(string content, int position)
    {
        var newLine = content.IndexOf('\n', position);
        return newLine == -1 ? content.Length : newLine + 1;
    }

    protected static int GetShebangLength(string content) =>
        content.StartsWith("#!", StringComparison.Ordinal) ? GetNextLineStart(content, 0) : 0;

    /// <summary>Whether the line is a comment. Only for the commenters that don't use comment blocks.</summary>
    protected virtual bool IsCommentLine(string line) =>
        line.StartsWith(LinePrefix.TrimEnd(), StringComparison.Ordinal);

    /// <summary>
    /// Values read from a one-line comment include its end marker, which would close the generated comment too early.
    /// </summary>
    // TODO[#25]: Drop this when the end markers are supported on read.
    private string TrimCommentEnd(string value)
    {
        var trimmed = value.TrimEnd();
        return CommentEndLine != null && trimmed.EndsWith(CommentEndLine, StringComparison.Ordinal)
            ? trimmed[..^CommentEndLine.Length].TrimEnd()
            : value;
    }

    private static bool IsMetadataLine(string line) =>
        CopyrightNotice.ContainsCopyrightNotice(line) || line.Contains("SPDX-License-Identifier:");

    public string GenerateHeader(
        IEnumerable<CopyrightNotice> copyrightNotices,
        IEnumerable<string> licenseIdentifiers)
    {
        return string.Concat(GenerateLines().Select(line => line + "\n"));

        IEnumerable<string> GenerateLines()
        {
            var hadAnyLine = false;
            var startLine = CommentStartLine;
            var needsSeparator = false;
            foreach (var copyrightNotice in copyrightNotices)
            {
                needsSeparator = true;
                if (!hadAnyLine && startLine != null) yield return startLine;
                yield return $"{LinePrefix}SPDX-FileCopyrightText: {TrimCommentEnd(copyrightNotice.FullText)}";
                hadAnyLine = true;
            }

            foreach (var licenseIdentifier in licenseIdentifiers)
            {
                if (needsSeparator) yield return LinePrefix.TrimEnd();
                needsSeparator = false;
                if (!hadAnyLine && startLine != null) yield return startLine;
                yield return $"{LinePrefix}SPDX-License-Identifier: {TrimCommentEnd(licenseIdentifier)}";
                hadAnyLine = true;
            }

            if (hadAnyLine && CommentEndLine is {} endLine) yield return endLine;
        }
    }

    public string RemoveHeader(string currentContent) =>
        string.Join("\n", RemoveHeader(currentContent.Split('\n'), out _));

    private List<string> RemoveHeader(string[] lines, out bool hasHeader)
    {
        hasHeader = false;

        // Lines that belong to the header only if there's metadata after them:
        var pendingLines = new List<string>();
        var isInsideBlock = false;
        var blockHasMetadata = false;
        for (var i = 0; i < lines.Length; ++i)
        {
            var line = lines[i].Trim();
            var opensBlock = !isInsideBlock
                             && CommentStartLine != null
                             && line.StartsWith(CommentStartLine, StringComparison.Ordinal);
            var isComment = CommentStartLine == null
                ? IsCommentLine(line)
                : isInsideBlock || opensBlock;

            var blockEnd = isComment && CommentEndLine != null
                ? line.IndexOf(CommentEndLine, StringComparison.Ordinal)
                : -1;
            var closesBlock = blockEnd != -1 && blockEnd + CommentEndLine!.Length == line.Length;
            var hasContentAfterBlock = blockEnd != -1 && !closesBlock;

            if (opensBlock) blockHasMetadata = false;

            if (isComment && !hasContentAfterBlock && IsMetadataLine(line))
            {
                hasHeader = true;
                blockHasMetadata = true;
                pendingLines.Clear();
            }
            else if (blockHasMetadata && isInsideBlock && line == CommentEndLine)
            {
                pendingLines.Clear();
            }
            else if (line == LinePrefix.TrimEnd() || (opensBlock && line == CommentStartLine))
            {
                pendingLines.Add(lines[i]);
            }
            else
            {
                // This line doesn't belong to the header, and thus the header has ended. If it has ended in the middle
                // of a comment block, then open the block again for the remaining text.
                List<string> result = [];
                if (isInsideBlock && blockHasMetadata)
                {
                    // The lines are only split by \n, so with the Windows line endings each of them ends with \r.
                    result.Add(lines[i - 1].EndsWith('\r') ? CommentStartLine + "\r" : CommentStartLine!);
                }

                return [..result, ..pendingLines, ..lines[i..]];
            }

            isInsideBlock = (isInsideBlock || opensBlock) && !closesBlock;
        }

        return pendingLines;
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

    protected override bool IsCommentLine(string line) =>
        base.IsCommentLine(line)
        || (line.StartsWith("/*", StringComparison.Ordinal)
            && line.IndexOf("*/", StringComparison.Ordinal) == line.Length - 2);
}

internal class HashCommenter : CommenterBase
{
    protected override string LinePrefix => "# ";
    protected override int GetPrologLength(string content) => GetShebangLength(content);
}

internal class PythonCommenter : HashCommenter
{
    // The encoding declaration only works on the first two lines, see https://peps.python.org/pep-0263/
    private static readonly Regex EncodingDeclaration = new(@"^[ \t\f]*#.*?coding[:=][ \t]*[-_.a-zA-Z0-9]+");

    protected override int GetPrologLength(string content)
    {
        var position = base.GetPrologLength(content);
        var nextLine = GetNextLineStart(content, position);
        return EncodingDeclaration.IsMatch(content[position..nextLine]) ? nextLine : position;
    }
}

internal class DockerfileCommenter : HashCommenter
{
    // Docker only recognizes these directives before any other comment, see
    // https://docs.docker.com/reference/dockerfile/#parser-directives
    private static readonly Regex ParserDirective = new(
        @"^\s*#\s*(syntax|escape|check)\s*=",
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

    // The whitespace after "xml" is to skip other processing instructions, such as <?xml-stylesheet ?>.
    private static readonly Regex Declaration = new(@"\A<\?xml\s.*?\?>(\s*?\n)?", RegexOptions.Singleline);

    protected override int GetPrologLength(string content) => Declaration.Match(content).Length;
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
