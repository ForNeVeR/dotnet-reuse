// SPDX-FileCopyrightText: 2026-2027 dotnet-reuse contributors <https://github.com/ForNeVeR/dotnet-reuse>
//
// SPDX-License-Identifier: MIT

using TruePath;
using TruePath.SystemIo;

namespace FVNever.Reuse.Tests;

// REUSE-IgnoreStart
public class ReuseDirectoryTests
{
    [Fact]
    public Task LicenseFileTakesPrecedenceOverInlineHeader() => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, "file.cs", """
            // SPDX-FileCopyrightText: 2026 Header Holder
            // SPDX-License-Identifier: Apache-2.0
            """);
        await WriteFile(dir, "file.cs.license", """
            SPDX-FileCopyrightText: 2026 Sidecar Holder
            SPDX-License-Identifier: MIT
            """);

        var entries = await ReadEntries(dir);

        Assert.Single(entries);
        AssertEntry(entries["file.cs"], ["MIT"], ["2026 Sidecar Holder"]);
    });

    [Fact]
    public Task EmptyLicenseFileStillHidesInlineHeader() => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, "file.cs", "// SPDX-License-Identifier: Apache-2.0\n");
        await WriteFile(dir, "file.cs.license", "");

        Assert.Empty(await ReadEntries(dir));
    });

    [Fact]
    public Task ReuseTomlFilesAreApplied() => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, "REUSE.toml", """
            version = 1

            [[annotations]]
            path = "**"
            SPDX-FileCopyrightText = "2026 Root Holder"
            SPDX-License-Identifier = "MIT"
            """);
        await WriteFile(dir, "sub/REUSE.toml", """
            version = 1

            [[annotations]]
            path = "*.bin"
            precedence = "aggregate"
            SPDX-FileCopyrightText = "2026 Sub Holder"
            SPDX-License-Identifier = "CC0-1.0"
            """);
        await WriteFile(dir, "plain.txt", "Nothing here.");
        await WriteFile(dir, "header.cs", """
            // SPDX-FileCopyrightText: 2026 Header Holder
            //
            // SPDX-License-Identifier: Apache-2.0
            """);
        await WriteFile(dir, "sub/data.bin", "data");
        await WriteFile(dir, "sub/image.bin", "image");
        await WriteFile(dir, "sub/image.bin.license", """
            SPDX-FileCopyrightText: 2026 Sidecar Holder

            SPDX-License-Identifier: GPL-3.0-or-later
            """);

        var entries = await ReadEntries(dir);

        Assert.DoesNotContain("REUSE.toml", entries.Keys);
        Assert.DoesNotContain("sub/REUSE.toml", entries.Keys);
        AssertEntry(entries["plain.txt"], ["MIT"], ["2026 Root Holder"]);
        AssertEntry(entries["header.cs"], ["Apache-2.0"], ["2026 Header Holder"]);
        AssertEntry(entries["sub/data.bin"], ["CC0-1.0", "MIT"], ["2026 Sub Holder", "2026 Root Holder"]);
        AssertEntry(
            entries["sub/image.bin"],
            ["CC0-1.0", "GPL-3.0-or-later"],
            ["2026 Sub Holder", "2026 Sidecar Holder"]);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task IgnoreFileAndDirectoryLinks(bool useGitignore) => DoWithTempDir(async dir =>
    {
        if (useGitignore)
            await WriteFile(dir, ".gitignore", "ignored.cs\n");
        await WriteFile(dir, "REUSE.toml", """
            version = 1

            [[annotations]]
            path = "**"
            SPDX-License-Identifier = "MIT"
            """);
        await WriteFile(dir, "src/file.cs", "class C {}");
        await WriteFile(dir, "ignored.cs", "class D {}");
        await WriteFile(dir, ".hidden", "data");
        File.CreateSymbolicLink((dir / "alias.cs").Value, "src/file.cs");
        Directory.CreateSymbolicLink((dir / "alias").Value, "src");

        var entries = await ReadEntries(dir);

        Assert.Contains("src/file.cs", entries.Keys);
        Assert.Contains(".hidden", entries.Keys);
        Assert.Equal(!useGitignore, entries.ContainsKey("ignored.cs"));
        Assert.DoesNotContain("alias.cs", entries.Keys);
        Assert.DoesNotContain("alias/file.cs", entries.Keys);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LinkedGitignoreIsNotApplied(bool link) => DoWithTempDir(async dir =>
    {
        // Git doesn't follow a symbolic link in place of a .gitignore file, see https://git-scm.com/docs/gitignore#_notes
        await WriteMetadata(dir, ".gitignore", "file.cs\n", link);
        await WriteFile(dir, "file.cs", "// SPDX-License-Identifier: MIT\n");

        var entries = await ReadEntries(dir);

        Assert.Equal(link, entries.ContainsKey("file.cs"));
    });

    [Fact]
    public Task EmptyFilesAreIgnoredEvenWithLicenseMetadata() => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, "empty.txt", "");
        await WriteFile(dir, "empty.txt.license", "SPDX-License-Identifier: MIT");
        await WriteFile(dir, "one.txt", " ");
        await WriteFile(dir, "one.txt.license", "SPDX-License-Identifier: MIT");

        var entries = await ReadEntries(dir);

        Assert.DoesNotContain("empty.txt", entries.Keys);
        AssertEntry(entries["one.txt"], ["MIT"], []);
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task LicenseFileOverridesHeaderEvenIfLinkedOrIgnored(bool link, bool ignore) => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, "file.cs", "// SPDX-License-Identifier: Apache-2.0\n");
        if (ignore)
            await WriteFile(dir, ".gitignore", "*.license\n");
        await WriteMetadata(dir, "file.cs.license", "SPDX-License-Identifier: MIT", link);

        var entries = await ReadEntries(dir);

        Assert.Single(entries);
        AssertEntry(entries["file.cs"], ["MIT"], []);
    });

    [Fact]
    public Task LinkedReuseTomlUsesTheDirectoryOfTheLink() => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, "rules.license", """
            version = 1

            [[annotations]]
            path = "plain.txt"
            SPDX-License-Identifier = "MIT"
            """);
        await WriteFile(dir, "plain.txt", "outside");
        await WriteFile(dir, "sub/plain.txt", "inside");
        File.CreateSymbolicLink((dir / "sub/REUSE.toml").Value, Path.Combine("..", "rules.license"));

        var entries = await ReadEntries(dir);

        Assert.Single(entries);
        AssertEntry(entries["sub/plain.txt"], ["MIT"], []);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task IgnoredReuseTomlIsNotRead(bool link) => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, ".gitignore", "sub/REUSE.toml\n");
        await WriteMetadata(dir, "sub/REUSE.toml", "this is not a valid TOML file", link);
        await WriteFile(dir, "sub/plain.txt", "Nothing here.");
        await WriteFile(dir, "REUSE.toml", """
            version = 1

            [[annotations]]
            path = "sub/plain.txt"
            SPDX-License-Identifier = "MIT"
            """);

        var entries = await ReadEntries(dir);

        AssertEntry(entries["sub/plain.txt"], ["MIT"], []);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task Dep5IsApplied(bool link, bool ignore) => DoWithTempDir(async dir =>
    {
        if (ignore)
            await WriteFile(dir, ".gitignore", ".reuse/dep5\n");
        await WriteMetadata(dir, ".reuse/dep5", """
            Files: *.txt
            Copyright: 2026 Dep5 Holder
            License: MIT
            """, link);
        await WriteFile(dir, "plain.txt", "Nothing here.");

        var entries = await ReadEntries(dir);

        AssertEntry(entries["plain.txt"], ["MIT"], ["2026 Dep5 Holder"]);
    });

    [Fact]
    public Task Dep5IsAppliedFromLinkedReuseDirectory() => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, "shared/dep5", """
            Files: *.txt
            Copyright: 2026 Dep5 Holder
            License: MIT
            """);
        Directory.CreateSymbolicLink((dir / ".reuse").Value, "shared");
        await WriteFile(dir, "plain.txt", "Nothing here.");

        var entries = await ReadEntries(dir);

        AssertEntry(entries["plain.txt"], ["MIT"], ["2026 Dep5 Holder"]);
    });

    [Fact]
    public Task Dep5FromLinkedReuseDirectoryConflictsWithReuseToml() => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, "shared/dep5", "Files: *\nLicense: MIT\n");
        Directory.CreateSymbolicLink((dir / ".reuse").Value, "shared");
        await WriteFile(dir, "REUSE.toml", "version = 1");

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => ReuseDirectory.ReadEntries(dir));
        Assert.Contains("must not be used simultaneously", exception.Message);
    });

    [Fact]
    public Task Dep5ConflictsWithRootReuseToml() => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, ".reuse/dep5", "Files: *\nLicense: MIT\n");
        await WriteFile(dir, "REUSE.toml", "version = 1");

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => ReuseDirectory.ReadEntries(dir));
        Assert.Contains("must not be used simultaneously", exception.Message);
    });

    [Theory]
    [InlineData(false, false, "")]
    [InlineData(true, false, "")]
    [InlineData(false, true, "")]
    [InlineData(false, false, ".reuse/dep5")]
    [InlineData(false, false, "sub/REUSE.toml")]
    [InlineData(true, true, ".reuse/dep5\nsub/REUSE.toml")]
    public Task Dep5AndReuseTomlCannotBeUsedTogether(
        bool linkDep5,
        bool linkToml,
        string ignore) => DoWithTempDir(async dir =>
    {
        await WriteFile(dir, ".gitignore", ignore);
        await WriteMetadata(dir, ".reuse/dep5", "Files: *\nLicense: MIT\n", linkDep5);
        // The conflict takes precedence over any parse error in the files.
        await WriteMetadata(dir, "sub/REUSE.toml", "not valid TOML", linkToml);

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => ReuseDirectory.ReadEntries(dir));
        Assert.Contains("must not be used simultaneously", exception.Message);
    });

    private static async Task<Dictionary<string, ReuseFileEntry>> ReadEntries(AbsolutePath dir)
    {
        var entries = await ReuseDirectory.ReadEntries(dir);
        return entries.ToDictionary(x => ((LocalPath)x.Path).RelativeTo(dir).Value.Replace('\\', '/'));
    }

    private static void AssertEntry(ReuseFileEntry entry, string[] licenses, string[] copyrights)
    {
        Assert.Equal(licenses, entry.LicenseIdentifiers);
        Assert.Equal(copyrights, entry.CopyrightNotices.Select(x => x.FullText));
    }

    private static async Task WriteMetadata(AbsolutePath dir, string name, string content, bool link)
    {
        if (!link)
        {
            await WriteFile(dir, name, content);
            return;
        }

        await WriteFile(dir, name + ".license", content);
        File.CreateSymbolicLink((dir / name).Value, Path.GetFileName(name) + ".license");
    }

    private static async Task WriteFile(AbsolutePath dir, string relativePath, string content)
    {
        var path = dir / relativePath;
        path.Parent!.Value.CreateDirectory();
        await path.WriteAllTextAsync(content);
    }

    private static async Task DoWithTempDir(Func<AbsolutePath, Task> action)
    {
        var tempDir = Temporary.CreateTempFolder();
        try
        {
            await action(tempDir);
        }
        finally
        {
            tempDir.DeleteDirectoryRecursively();
        }
    }
}
// REUSE-IgnoreEnd
