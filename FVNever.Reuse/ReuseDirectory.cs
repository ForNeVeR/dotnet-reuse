// SPDX-FileCopyrightText: 2024-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

using System.Text;
using FVNever.Reuse.Dep5;
using FVNever.Reuse.ReuseToml;
using GitignoreParserNet;
using Microsoft.Extensions.FileSystemGlobbing;
using TruePath;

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
    /// directory, which is prohibited by the REUSE specification.
    /// </exception>
    /// <remarks>
    /// <para>
    ///     An adjacent <c>.license</c> file takes precedence over the original file under the
    ///     <a href="https://reuse.software/spec-3.3/#order-of-precedence">REUSE order of precedence</a>.
    ///     A symbolic link at that path is ignored.
    /// </para>
    /// <para>
    ///     <c>REUSE.toml</c> files are read from any directory level (except the ones ignored by VCS), and the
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
        var allFiles = await EnumerateFiles(directory).ConfigureAwait(false);
        var reuseToml = await ReadReuseTomlFiles(allFiles).ConfigureAwait(false);
        var dep5Path = directory / ".reuse/dep5";
        var hasDep5 = allFiles.Contains(dep5Path);
        if (!reuseToml.IsEmpty && hasDep5)
            throw new Exception(
                $"Both \"{dep5Path}\" and {ReuseTomlFile.FileName} files are present in directory \"{directory}\". " +
                "According to the REUSE specification, they must not be used simultaneously.");

        var dep5 = hasDep5 ? await ReadDep5File(dep5Path).ConfigureAwait(false) : [];
        // According to the spec, REUSE.toml files are not Covered Files, so they are not listed.
        var coveredFiles = allFiles.Where(file => file.FileName != ReuseTomlFile.FileName);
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
        if (new FileInfo(licenseFile.Value) is not { Exists: true, LinkTarget: null })
            return await ReuseFileEntry.ReadFromFile(file).ConfigureAwait(false);

        var entry = await ReuseFileEntry.ReadFromFile(licenseFile).ConfigureAwait(false);
        return entry == null ? null : entry with { Path = file };
    }

    private static async Task<List<AbsolutePath>> EnumerateFiles(AbsolutePath directory)
    {
        await Task.Yield();

        // Use the same traversal with or without .gitignore. GitignoreParser.Parse
        // does its own recursive walk, including linked directories.
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };
        // TODO[#19]: Support nested .gitignore files on parent/child levels
        // TODO[#20]: Files explicitly added to Git may still match .gitignore.
        var gitIgnore = new FileInfo((directory / ".gitignore").Value);
        var parser = gitIgnore.Exists && gitIgnore.LinkTarget == null
            ? new GitignoreParser(gitIgnore.FullName, Encoding.UTF8)
            : null;

        var gitDirectory = directory / ".git";
        return new DirectoryInfo(directory.Value).EnumerateFiles("*", options)
            .Where(file => file.Length != 0)
            .Where(file => parser == null || parser.Accepts(Path.GetRelativePath(directory.Value, file.FullName)))
            .Select(file => new AbsolutePath(file.FullName))
            .Where(file => !new LocalPath(gitDirectory).IsPrefixOf(file)
                           && !file.FileName.EndsWith(".license")
                           && file.FileName != "LICENSE.txt"
                           && file.Parent?.FileName != "LICENSES") // TODO[#21]: Verify with the spec
            .ToList();
    }

    private static async Task<NestedReuseToml> ReadReuseTomlFiles(IEnumerable<AbsolutePath> files)
    {
        // Note that the files ignored by VCS are already filtered out by EnumerateFiles, as the spec requires.
        var tomlFiles = await Task.WhenAll(
            files
                .Where(file => file.FileName == ReuseTomlFile.FileName)
                .Select(ReuseTomlFile.ReadFile)
        ).ConfigureAwait(false);
        return new NestedReuseToml(tomlFiles);
    }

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
