// SPDX-FileCopyrightText: 2024-2027 dotnet-reuse contributors <https://github.com/ForNeVeR/dotnet-reuse>
//
// SPDX-License-Identifier: MIT

using System.IO.Enumeration;
using System.Text;
using FVNever.Reuse.Dep5;
using FVNever.Reuse.ReuseToml;
using GitignoreParserNet;
using Microsoft.Extensions.FileSystemGlobbing;
using TruePath;
using TruePath.SystemIo;

namespace FVNever.Reuse;

/// <summary>
/// Provides high-level operations for scanning a directory and extracting REUSE licensing information
/// from files, sidecar <c>.license</c> files, <c>REUSE.toml</c> files, and DEP-5 metadata.
/// </summary>
public static class ReuseDirectory
{
    /// <summary>
    /// Reads all REUSE entries discoverable within the specified directory.
    /// Symbolic links and empty files are not covered. Linked directories are not traversed.
    /// </summary>
    /// <param name="directory">Absolute path to the base directory to scan.</param>
    /// <returns>
    /// A task that produces a list of <see cref="ReuseFileEntry"/> values. Each entry corresponds to a file
    /// for which licensing information was found in-place, in a sidecar <c>.license</c> file, via matching
    /// <c>REUSE.toml</c> annotations, or via a matching DEP-5 stanza.
    /// </returns>
    /// <exception cref="Exception">
    /// A <c>REUSE.toml</c> file is invalid, or both <c>REUSE.toml</c> and <c>.reuse/dep5</c> files are present in the
    /// directory. This conflict is checked even for symbolic links and files ignored by VCS.
    /// </exception>
    /// <remarks>
    /// <para>
    ///     An adjacent <c>.license</c> file takes precedence over the original file under the
    ///     <a href="https://reuse.software/spec-3.3/#order-of-precedence">REUSE order of precedence</a>.
    ///     Both <c>.license</c> and <c>.reuse/dep5</c> files are read even if linked or ignored by VCS.
    /// </para>
    /// <para>
    ///     <c>REUSE.toml</c> files, including symbolic links, are read at every level unless ignored by VCS. The
    ///     licensing information from them is combined with the information from the files according to the
    ///     <c>precedence</c> rules from <a href="https://reuse.software/spec-3.3/#reusetoml">the specification</a>.
    ///     The <c>REUSE.toml</c> files themselves are not <b>Covered Files</b>, so no entries are returned for them.
    /// </para>
    /// <para>
    ///     Note that for related formats that don't follow the REUSE specification strictly, e.g., the
    ///     <a href="https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/">DEP5 machine-readable
    ///     <c>debian/copyright</c> file contents</a>, this method does its best to parse the copyright notices in the
    ///     typical form they are provided, but can't guarantee their correctness.
    /// </para>
    /// </remarks>
    public static async Task<List<ReuseFileEntry>> ReadEntries(AbsolutePath directory)
    {
        var (coveredFiles, tomlFiles, dep5Path) = await EnumerateFiles(directory).ConfigureAwait(false);
        var annotations = await Task.WhenAll(tomlFiles.Select(ReuseTomlFile.ReadFile)).ConfigureAwait(false);
        var reuseToml = new NestedReuseToml(annotations);
        var dep5 = dep5Path is { } path ? await ReadDep5File(path).ConfigureAwait(false) : [];
        var results = await Task.WhenAll(coveredFiles.Select(async file =>
        {
            var localEntry = await ReadLocalEntry(file).ConfigureAwait(false);
            return reuseToml.IsEmpty
                ? localEntry ?? FindDep5Entry(dep5, directory, file)
                : reuseToml.Resolve(file, localEntry);
        })).ConfigureAwait(false);
        return results.Where(x => x != null).ToList()!;
    }

    private static async Task<ReuseFileEntry?> ReadLocalEntry(AbsolutePath file)
    {
        var licenseFile = ReuseFileEntry.GetLicenseFilePath(file);
        if (!licenseFile.ExistsFile())
            return await ReuseFileEntry.ReadFromFile(file).ConfigureAwait(false);

        var entry = await ReuseFileEntry.ReadFromFile(licenseFile).ConfigureAwait(false);
        return entry == null ? null : entry with { Path = file };
    }

    private static async Task<(List<AbsolutePath> CoveredFiles, List<AbsolutePath> TomlFiles, AbsolutePath? Dep5Path)>
        EnumerateFiles(AbsolutePath directory)
    {
        await Task.Yield();

        // TODO[#19]: Support nested .gitignore files on parent/child levels
        // TODO[#20]: Files explicitly added to Git may still match .gitignore.
        var gitIgnore = new FileInfo((directory / ".gitignore").Value);
        var parser = gitIgnore.Exists && gitIgnore.LinkTarget == null
            ? new GitignoreParser(gitIgnore.FullName, Encoding.UTF8)
            : null;

        // Skip linked directories before descending, but keep linked files visible
        // so they can supply metadata. GitignoreParser.Parse follows directory links.
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = false
        };
        var files = new FileSystemEnumerable<FileInfo>(
            directory.Value, (ref entry) => (FileInfo)entry.ToFileSystemInfo(), options)
        {
            ShouldIncludePredicate = (ref entry) => !entry.IsDirectory && entry.FileName is not ".git",
            ShouldRecursePredicate = (ref entry) =>
                entry.FileName is not ".git" && !IsLink(entry.ToFileSystemInfo())
        };

        var dep5Path = directory / ".reuse/dep5";
        var hasDep5 = dep5Path.ExistsFile(); // not found by the enumeration if .reuse is a link
        var hasToml = false;
        var coveredFiles = new List<AbsolutePath>();
        var tomlFiles = new List<AbsolutePath>();
        foreach (var file in files)
        {
            var path = new AbsolutePath(file.FullName);
            if (path == dep5Path)
                continue;

            // Ignoring a TOML file suppresses its annotations but not a conflict with DEP5.
            var isToml = file.Name == ReuseTomlFile.FileName;
            hasToml |= isToml;
            if (parser != null && !parser.Accepts(path.RelativeTo(directory).Value))
                continue;
            if (isToml)
                tomlFiles.Add(path);
            else if (!IsLink(file) && file.Length != 0
                     && path.GetExtensionWithDot() != ".license" && path.FileName != "LICENSE.txt"
                     && path.Parent?.FileName != "LICENSES") // TODO[#21]: Verify with the spec
                coveredFiles.Add(path);
        }

        if (hasToml && hasDep5)
            throw new Exception(
                $"Both \"{dep5Path}\" and {ReuseTomlFile.FileName} files are present in directory \"{directory}\". " +
                "According to the REUSE specification, they must not be used simultaneously.");

        return (coveredFiles, tomlFiles, hasDep5 ? dep5Path : null);
    }

    /// <remarks>
    /// On Windows, not every reparse point is a link: e.g., deduplicated files and virtual file system placeholders are
    /// reparse points as well, but should be treated as regular files.
    /// </remarks>
    private static bool IsLink(FileSystemInfo entry) =>
        entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry.LinkTarget != null;

    private static async Task<List<DebianCopyrightFilesEntry>> ReadDep5File(AbsolutePath dep5Path)
    {
        using var stream = File.OpenText(dep5Path.Value);
        var file = await DebianControlFile.Read(stream).ConfigureAwait(false);

        var entries = file.Stanzas.Select(DebianCopyrightFilesEntry.Read).Where(x => x != null).ToList();

        // According to the spec: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
        // > Multiple Files stanzas are allowed. The last stanza that matches a particular file applies to it.
        // > More general stanzas should therefore be given first, followed by more specific overrides.
        // Thus, let's reverse the stanza order here, and choose the first corresponding stanza in the later code.
        entries.Reverse();
        return entries!;
    }

    private static ReuseFileEntry? FindDep5Entry(
        List<DebianCopyrightFilesEntry> dep5,
        AbsolutePath directory,
        AbsolutePath path)
    {
        // Mind the order from the comment in the ReadDep5File method.
        var entry = dep5.FirstOrDefault(x => x.Matcher.Match(directory.Value, path.Value).HasMatches);
        return entry == null
            ? null
            : new ReuseFileEntry(path, [entry.License], [..entry.Copyright]);
    }
}
