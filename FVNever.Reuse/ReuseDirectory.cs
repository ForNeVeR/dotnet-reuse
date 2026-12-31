// SPDX-FileCopyrightText: 2024-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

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
    /// Lists the files considered by <see cref="ReadEntries"/>, including those with no licensing information.
    /// </summary>
    /// <param name="directory">Absolute path to the base directory to scan.</param>
    /// <returns>
    /// A task that produces the absolute paths of the covered files. A sidecar <c>.license</c> file is
    /// represented by the path of the file it describes.
    /// </returns>
    /// <remarks>This operation does not parse file headers, sidecars, <c>REUSE.toml</c> or DEP-5 metadata.</remarks>
    public static async Task<List<AbsolutePath>> ListCoveredFiles(AbsolutePath directory)
    {
        var files = await EnumerateFiles(directory).ConfigureAwait(false);
        return SelectCoveredFiles(directory, files).ToList();
    }

    /// <summary>
    /// Reads all REUSE entries discoverable within the specified directory.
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
    ///     If a file has an adjacent <c>.license</c> file, the contents of the original file are ignored, as required by
    ///     the <a href="https://reuse.software/spec-3.3/#order-of-precedence">REUSE order of precedence</a>.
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
        var dep5Path = GetDep5Path(directory);
        if (!reuseToml.IsEmpty && dep5Path.ExistsFile())
            throw new Exception(
                $"Both \"{dep5Path}\" and {ReuseTomlFile.FileName} files are present in directory \"{directory}\". " +
                "According to the REUSE specification, they must not be used simultaneously.");

        var dep5 = await ReadDep5File(directory).ConfigureAwait(false);
        var coveredFiles = SelectCoveredFiles(directory, allFiles);
        var results = await Task.WhenAll(coveredFiles.Select(async file =>
        {
            var localEntry = await ReadLocalEntry(file).ConfigureAwait(false);
            return reuseToml.IsEmpty
                ? localEntry ?? FindDep5Entry(dep5, directory, file)
                : reuseToml.Resolve(file, localEntry);
        })).ConfigureAwait(false);
        return results.Where(x => x != null).ToList()!;
    }

    private static IEnumerable<AbsolutePath> SelectCoveredFiles(AbsolutePath directory, IEnumerable<AbsolutePath> files)
    {
        // Metadata sources are used to resolve entries, but are not themselves covered files.
        var metadataDirectory = new LocalPath(directory / ".reuse");
        return files.Where(file => file.FileName != ReuseTomlFile.FileName && !metadataDirectory.IsPrefixOf(file));
    }

    private static async Task<ReuseFileEntry?> ReadLocalEntry(AbsolutePath file)
    {
        var licenseFile = ReuseFileEntry.GetLicenseFilePath(file);
        if (!licenseFile.ExistsFile())
            return await ReuseFileEntry.ReadFromFile(file).ConfigureAwait(false);

        var entry = await ReuseFileEntry.ReadFromFile(licenseFile).ConfigureAwait(false);
        return entry == null ? null : entry with { Path = file };
    }

    private static async Task<List<AbsolutePath>> EnumerateFiles(AbsolutePath directory)
    {
        await Task.Yield();

        IEnumerable<AbsolutePath> allFiles;

        var gitIgnorePath = directory / ".gitignore";
        if (!File.Exists(gitIgnorePath.Value))
        {
            allFiles = Directory.EnumerateFiles(directory.Value, "*", SearchOption.AllDirectories)
                .Select(x => new AbsolutePath(x));
        }
        else // TODO[#19]: Support nested .gitignore files on parent/child levels
        {
            // TODO[#20]: Currently, this could filter out files that are in .gitignore but are explicitly added.
            var (accepted, _) = GitignoreParser.Parse(gitIgnorePath.Value, Encoding.UTF8);
            allFiles = accepted
                .Where(x => !x.EndsWith("/"))
                .Select(x => directory / x)
                .Where(x => File.Exists(x.Value));
        }

        var gitDirectory = directory / ".git";
        return allFiles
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

    private static AbsolutePath GetDep5Path(AbsolutePath directory) => directory / ".reuse/dep5";

    private static async Task<List<DebianCopyrightFilesEntry>> ReadDep5File(AbsolutePath directory)
    {
        var dep5Path = GetDep5Path(directory);
        if (!dep5Path.ExistsFile())
            return [];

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
