// SPDX-FileCopyrightText: 2024-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using System.Text;
using System.Text.Unicode;
using FVNever.Reuse.Commenters;
using TruePath;
using TruePath.SystemIo;

namespace FVNever.Reuse;

/// <summary>
/// Represents REUSE metadata collected for a single file, including licenses, copyright notices and contributors.
/// </summary>
/// <param name="Path">The absolute path to the file the entry refers to.</param>
/// <param name="LicenseIdentifiers">A list of SPDX license identifiers associated with the file.</param>
/// <param name="CopyrightNotices">A list of copyright notices associated with the file.</param>
public record ReuseFileEntry(
    AbsolutePath Path,
    ImmutableArray<string> LicenseIdentifiers,
    ImmutableArray<CopyrightNotice> CopyrightNotices)
{
    internal static AbsolutePath GetLicenseFilePath(AbsolutePath file) => new(file.Value + ".license");

    /// <summary>Reads the REUSE information exclusively from the provided file.</summary>
    /// <remarks>Note it doesn't look into DEP5 or <c>.license</c> file.</remarks>
    internal static async Task<ReuseFileEntry?> ReadFromFile(AbsolutePath file)
    {
        if (!File.Exists(file.Value))
            return null;

        using var stream = File.OpenText(file.Value);

        // TODO[#22]: Support snippets as well

        var text = await stream.ReadToEndAsync();
        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var filteredLines = FilterIgnoredBlocks(lines);

        var (licenseIdentifiers, copyrightNotices, contributors) = CollectStatements(filteredLines);
        if (licenseIdentifiers.Count == 0 && copyrightNotices.Count == 0 && contributors.Count == 0)
            return null;

        return new ReuseFileEntry(
            file,
            [..licenseIdentifiers],
            [..copyrightNotices])
        {
            Contributors = [..contributors]
        };
    }

    /// <summary>Credits from <c>SPDX-FileContributor</c> tags, in file order.</summary>
    /// <remarks>
    /// These credits are collected on read.
    /// <see cref="UpdateFileContents(UnknownFileTypeBehavior, ICommenter)"/> does not write them.
    /// </remarks>
    public ImmutableArray<string> Contributors { get; init; } = [];

    internal bool HasLicensingInformation => !LicenseIdentifiers.IsDefaultOrEmpty || !CopyrightNotices.IsDefaultOrEmpty;

    private static IEnumerable<string> FilterIgnoredBlocks(IEnumerable<string> input)
    {
        var ignoring = false;  // TODO[#24]: Should we support nested ignore/unignore blocks?
        foreach (var line in input)
        {
            if (line.Contains("REUSE-IgnoreStart"))
            {
                ignoring = true;
                continue;
            }

            if (line.Contains("REUSE-IgnoreEnd"))
            {
                ignoring = false;
                continue;
            }

            if (!ignoring)
            {
                yield return line;
            }
        }
    }

    // REUSE-IgnoreStart

    private static (List<string> Licenses, List<CopyrightNotice> CopyrightNotices, List<string> Contributors)
        CollectStatements(IEnumerable<string> lines)
    {
        // TODO[#25]: Support inverted comment markers, see https://github.com/fsfe/reuse-tool/issues/343
        var licenses = new List<string>();
        var copyrights = new List<CopyrightNotice>();
        var contributors = new List<string>();
        foreach (var line in lines)
        {
            const string contributorTag = "SPDX-FileContributor:";
            var index = line.IndexOf(contributorTag, StringComparison.Ordinal);
            if (index >= 0)
            {
                var credit = line[(index + contributorTag.Length)..].Trim();
                if (credit.Length != 0)
                    contributors.Add(credit);
                continue;
            }

            if (line.Contains("SPDX-License-Identifier:"))
            {
                licenses.Add(line.Split("SPDX-License-Identifier:", 2)[1].Trim());
                continue;
            }

            if (CopyrightNotice.ContainsCopyrightNotice(line))
            {
                copyrights.Add(CopyrightNotice.Parse(line));
            }
        }

        return (licenses, copyrights, contributors);
    }

    /// <summary>
    /// <para>Update the file REUSE headers with the data from this object, replacing the existing headers.</para>
    /// <para>
    ///     If an adjacent <c>.license</c> file exists, only that file is updated.
    /// </para>
    /// <para>
    ///     This method will try to detect binary files, and automatically put the metadata for them into the
    ///     corresponding <c>.license</c> files. Any file that is not valid UTF-8 is treated as binary, because it cannot
    ///     be written back without losses.
    /// </para>
    /// <para>
    ///     The same applies to the text file types for which a comment header is impossible or impractical:
    ///     <c>.json</c> and <c>.slnx</c>.
    /// </para>
    /// <para>
    ///     If the beginning of the file has a special meaning (a shebang, an XML declaration, YAML front matter in a
    ///     Markdown file, an encoding declaration in a Python file, or parser directives in a Dockerfile), it is kept in
    ///     place, and the headers are put after it. If a Markdown file already has the headers in the comments at the
    ///     start of its front matter, they are updated there.
    /// </para>
    /// <para>
    ///     The headers are written with the first line ending used in the file, or with <c>\n</c> if there are none. The
    ///     line endings in the rest of the file are not changed.
    /// </para>
    /// </summary>
    /// <param name="unknownFileTypeBehavior">
    /// What to do if the <paramref name="commenter"/> is not passed, and cannot be chosen by the file type. Has no effect
    /// if the metadata is written to a <c>.license</c> file.
    /// </param>
    /// <param name="commenter">
    /// The commenter used to write the metadata into the file itself, for any type of text file. If not passed, it is
    /// chosen by the file type. Has no effect on binary files or files with an existing <c>.license</c> file.
    /// The header from a custom commenter is always put at the very beginning of the file, even before a shebang,
    /// an XML declaration, etc.
    /// </param>
    /// <exception cref="Exception">
    /// The file type is unknown, and <paramref name="unknownFileTypeBehavior"/> is
    /// <see cref="UnknownFileTypeBehavior.Error"/>; or the <c>.license</c> file to update is not a valid UTF-8 text file.
    /// </exception>
    /// <remarks>
    /// <para>
    ///     Note that this method guarantees correct updates only for quite strict formats of metadata — mostly for the
    ///     data it has saved itself.
    /// </para>
    /// <para>
    ///     For any data format that is not strict (e.g., additional comments, additional letters, additional empty
    ///     lines, metadata not at the very beginning of the file, etc.), it does the best effort of preserving the
    ///     existing data in the file, but will require manual review of the changes applied.
    /// </para>
    /// </remarks>
    public async Task UpdateFileContents(
        UnknownFileTypeBehavior unknownFileTypeBehavior,
        ICommenter? commenter = null)
    {
        var licenseFile = GetLicenseFilePath(Path);
        var isLicenseFile = Path.GetExtensionWithoutDot() == "license";
        if ((!isLicenseFile && licenseFile.ExistsFile())
            || await IsBinaryFile()
            || (commenter is null && DefaultCommenters.ShouldUseLicenseFile(Path)))
        {
            if (isLicenseFile)
            {
                throw new Exception(
                    $"Invalid request: file \"{Path}\" is detected as binary. Cannot update the metadata.");
            }

            await UpdateFileContents(
                licenseFile,
                LicenseIdentifiers,
                CopyrightNotices,
                new PlainTextCommenter());
            return;
        }

        await UpdateFileContents(
            Path,
            LicenseIdentifiers,
            CopyrightNotices,
            commenter ?? DefaultCommenters.Guess(Path) ?? GetFallbackCommenter(unknownFileTypeBehavior));
    }

    private ICommenter GetFallbackCommenter(UnknownFileTypeBehavior behavior) => behavior switch
    {
        UnknownFileTypeBehavior.PlainText => new PlainTextCommenter(),
        UnknownFileTypeBehavior.Error => throw new Exception(
            $"Unknown type of file \"{Path}\". Cannot update the metadata without an explicitly passed commenter."),
        _ => throw new ArgumentOutOfRangeException(nameof(behavior), behavior, "Unknown behavior value.")
    };

    /// <summary>
    /// Combines multiple <see cref="ReuseFileEntry"/> values into a single set by preserving relative order and removing duplicates.
    /// </summary>
    /// <param name="baseDirectory">The directory to calculate relative ordering of files for deterministic output.</param>
    /// <param name="entries">A sequence of entries to combine.</param>
    /// <returns>A combined entry with deduplicated license identifiers, copyright notices and contributors.</returns>
    public static ReuseCombinedEntry CombineEntries(AbsolutePath baseDirectory, IEnumerable<ReuseFileEntry> entries)
    {
        var licenses = new List<string>();
        var copyrights = new List<CopyrightNotice>();
        var contributors = new List<string>();
        var licenseHash = new HashSet<string>();
        var copyrightHash = new HashSet<CopyrightNotice>();
        var contributorHash = new HashSet<string>();
        foreach (var entry in entries.OrderBy(x => ((LocalPath)x.Path).RelativeTo(baseDirectory).Value))
        {
            licenses.AddRange(entry.LicenseIdentifiers.Where(license => licenseHash.Add(license)));
            copyrights.AddRange(entry.CopyrightNotices.Where(statement => copyrightHash.Add(statement)));
            contributors.AddRange(entry.Contributors.Where(contributorHash.Add));
        }

        return new ReuseCombinedEntry([..licenses], [..copyrights]) { Contributors = [..contributors] };
    }

    private async Task<bool> IsBinaryFile()
    {
        // TODO: Improve this detection: read only first several kibibytes of the file.
        var data = await Path.ReadAllBytesAsync();
        return data.Any(x => x == 0) || !Utf8.IsValid(data);
    }

    private static async Task UpdateFileContents(
        AbsolutePath path,
        IEnumerable<string> licenseIdentifiers,
        IEnumerable<CopyrightNotice> copyrightNotices,
        ICommenter commenter)
    {
        if (!path.Exists())
        {
            await path.WriteAllTextAsync(commenter.GenerateHeader(copyrightNotices, licenseIdentifiers));
            return;
        }

        var data = await path.ReadAllBytesAsync();
        if (!Utf8.IsValid(data))
        {
            throw new Exception($"File \"{path}\" is not valid UTF-8. Cannot update the metadata.");
        }

        var byteOrderMark = Encoding.UTF8.GetPreamble();
        if (!data.AsSpan().StartsWith(byteOrderMark)) byteOrderMark = [];

        var currentContent = Encoding.UTF8.GetString(data.AsSpan(byteOrderMark.Length));
        var newContent = UpdateContent(currentContent, licenseIdentifiers, copyrightNotices, commenter);
        await path.WriteAllBytesAsync([..byteOrderMark, ..Encoding.UTF8.GetBytes(newContent)]);
    }

    private static string UpdateContent(
        string currentContent,
        IEnumerable<string> licenseIdentifiers,
        IEnumerable<CopyrightNotice> copyrightNotices,
        ICommenter commenter)
    {
        if (commenter is CommenterBase builtInCommenter)
            return builtInCommenter.UpdateHeader(currentContent, copyrightNotices, licenseIdentifiers);

        var header = commenter.GenerateHeader(copyrightNotices, licenseIdentifiers);
        return LineEndings.Convert(header, LineEndings.Detect(currentContent))
               + commenter.RemoveHeader(currentContent);
    }

    // REUSE-IgnoreEnd

    /// <summary>
    /// Determines whether this entry is equal to <paramref name="other"/>: the paths should be equal, and the license
    /// identifiers, copyright notices and contributors should have equal contents in the same order.
    /// </summary>
    /// <param name="other">The entry to compare with.</param>
    /// <returns><c>true</c> if the entries are equal; otherwise, <c>false</c>.</returns>
    public virtual bool Equals(ReuseFileEntry? other)
    {
        if (ReferenceEquals(this, other)) return true;
        return other is not null
               && EqualityContract == other.EqualityContract
               && Path == other.Path
               && ImmutableArrayEquality.Equals(LicenseIdentifiers, other.LicenseIdentifiers)
               && ImmutableArrayEquality.Equals(CopyrightNotices, other.CopyrightNotices)
               && ImmutableArrayEquality.Equals(Contributors, other.Contributors);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EqualityContract);
        hash.Add(Path);
        ImmutableArrayEquality.AddTo(ref hash, LicenseIdentifiers);
        ImmutableArrayEquality.AddTo(ref hash, CopyrightNotices);
        ImmutableArrayEquality.AddTo(ref hash, Contributors);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Represents a combined view of REUSE metadata after merging multiple file entries.
/// </summary>
/// <param name="LicenseIdentifiers">Deduplicated SPDX license identifiers in their combined order.</param>
/// <param name="CopyrightNotices">Deduplicated copyright notices in their combined order.</param>
public record ReuseCombinedEntry(
    ImmutableArray<string> LicenseIdentifiers,
    ImmutableArray<CopyrightNotice> CopyrightNotices)
{
    /// <summary>Distinct contributor credits in the order in which they were first encountered.</summary>
    public ImmutableArray<string> Contributors { get; init; } = [];

    /// <summary>
    /// Determines whether this entry is equal to <paramref name="other"/>: the license identifiers, copyright
    /// notices and contributors should have equal contents in the same order.
    /// </summary>
    /// <param name="other">The entry to compare with.</param>
    /// <returns><c>true</c> if the entries are equal; otherwise, <c>false</c>.</returns>
    public virtual bool Equals(ReuseCombinedEntry? other)
    {
        if (ReferenceEquals(this, other)) return true;
        return other is not null
               && EqualityContract == other.EqualityContract
               && ImmutableArrayEquality.Equals(LicenseIdentifiers, other.LicenseIdentifiers)
               && ImmutableArrayEquality.Equals(CopyrightNotices, other.CopyrightNotices)
               && ImmutableArrayEquality.Equals(Contributors, other.Contributors);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EqualityContract);
        ImmutableArrayEquality.AddTo(ref hash, LicenseIdentifiers);
        ImmutableArrayEquality.AddTo(ref hash, CopyrightNotices);
        ImmutableArrayEquality.AddTo(ref hash, Contributors);
        return hash.ToHashCode();
    }
}

file static class ImmutableArrayEquality
{
    public static bool Equals<T>(ImmutableArray<T> a, ImmutableArray<T> b)
    {
        if (a.IsDefault || b.IsDefault) return a.IsDefault == b.IsDefault;
        return a.AsSpan().SequenceEqual(b.AsSpan(), EqualityComparer<T>.Default);
    }

    public static void AddTo<T>(ref HashCode hash, ImmutableArray<T> array)
    {
        if (array.IsDefault)
        {
            hash.Add(-1);
            return;
        }

        hash.Add(array.Length);
        foreach (var item in array)
            hash.Add(item);
    }
}
