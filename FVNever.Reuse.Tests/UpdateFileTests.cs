// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using FVNever.Reuse.Commenters;
using TruePath;
using TruePath.SystemIo;

namespace FVNever.Reuse.Tests;

// REUSE-IgnoreStart
public class UpdateFileTests
{
    private static readonly ImmutableArray<string> Licenses = ["MIT"];
    private static readonly ImmutableArray<CopyrightNotice> Contributors = [
        new("Friedrich von Never <friedrich@fornever.me>", [], "Friedrich von Never", "friedrich@fornever.me")
    ];

    [Fact]
    public Task UpdateEmptyFile() => DoTest(
        "",
        x => new ReuseFileEntry(x / "file.cs", Licenses, Contributors),
        """
        // SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>
        //
        // SPDX-License-Identifier: MIT
        """);

    [Fact]
    public Task UpdateExistingFile() => DoTest(
        """
        // SPDX-FileCopyrightText: None
        //

        namespace Foo;
        """,
        x => new ReuseFileEntry(x / "file.cs", Licenses, Contributors),
        """
        // SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>
        //
        // SPDX-License-Identifier: MIT
        //

        namespace Foo;
        """);

    [Fact]
    public Task UpdateXmlFile() => DoTest(
        "",
        x => new ReuseFileEntry(x / "file.xml", Licenses, Contributors),
        """
        <!--
        SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>

        SPDX-License-Identifier: MIT
        -->
        """);

    [Fact]
    public Task UpdatePowerShellFile() => DoTest(
        "",
        x => new ReuseFileEntry(x / "file.ps1", Licenses, Contributors),
        """
        # SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>
        #
        # SPDX-License-Identifier: MIT
        """);

    [Fact]
    public Task UpdateCssFile() => DoTest(
        "",
        x => new ReuseFileEntry(x / "file.css", Licenses, Contributors),
        """
        /*
        SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>

        SPDX-License-Identifier: MIT
        */
        """);

    [Fact]
    public Task UpdateSqlFile() => DoTest(
        "",
        x => new ReuseFileEntry(x / "file.sql", Licenses, Contributors),
        """
        -- SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>
        --
        -- SPDX-License-Identifier: MIT
        """);

    [Fact]
    public Task UpdateTextFile() => DoTest(
        "",
        x => new ReuseFileEntry(x / "file.txt", Licenses, Contributors),
        """
        SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>

        SPDX-License-Identifier: MIT
        """);

    [Theory]
    [InlineData("file.fs")]
    [InlineData("file.fsi")]
    [InlineData("file.fsx")]
    [InlineData("file.js")]
    [InlineData("file.ts")]
    public Task UpdateFileWithSlashComments(string fileName) => DoTest(
        "content\n",
        x => new ReuseFileEntry(x / fileName, Licenses, Contributors),
        """
        // SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>
        //
        // SPDX-License-Identifier: MIT
        content
        """);

    [Theory]
    [InlineData("file.py")]
    [InlineData("file.sh")]
    [InlineData("file.toml")]
    [InlineData("file.yaml")]
    [InlineData("file.dockerfile")]
    [InlineData("Dockerfile")]
    public Task UpdateFileWithHashComments(string fileName) => DoTest(
        "content\n",
        x => new ReuseFileEntry(x / fileName, Licenses, Contributors),
        """
        # SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>
        #
        # SPDX-License-Identifier: MIT
        content
        """);

    [Theory]
    [InlineData("file.csproj")]
    [InlineData("file.fsproj")]
    [InlineData("file.props")]
    [InlineData("file.targets")]
    public Task UpdateFileWithXmlComments(string fileName) => DoTest(
        "<Project />\n",
        x => new ReuseFileEntry(x / fileName, Licenses, Contributors),
        """
        <!--
        SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>

        SPDX-License-Identifier: MIT
        -->
        <Project />
        """);

    [Fact]
    public Task UpdateBinaryFile() => DoWithTempDir(async dir =>
    {
        var file = dir / "file.png";
        byte[] bytes = [0];
        await file.WriteAllBytesAsync(bytes);

        var entry = new ReuseFileEntry(file, Licenses, Contributors);
        await entry.UpdateFileContents();

        Assert.Equal(bytes, await entry.Path.ReadAllBytesAsync());
        var licenseFile = file.Parent!.Value / "file.png.license";
        var actualLicenseContent = await licenseFile.ReadAllTextAsync();
        var expectedLicense = """
                              SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>

                              SPDX-License-Identifier: MIT
                              """;
        Assert.Equal(
            expectedLicense.ReplaceLineEndings("\n").TrimEnd(),
            actualLicenseContent.ReplaceLineEndings("\n").TrimEnd());
    });

    [Theory]
    [InlineData("file.json", null)]
    [InlineData("file.slnx", null)]
    [InlineData("file.json", "SPDX-FileCopyrightText: None\n\nSPDX-License-Identifier: Apache-2.0\n")]
    [InlineData("file.slnx", "SPDX-FileCopyrightText: None\n\nSPDX-License-Identifier: Apache-2.0\n")]
    public Task UpdateFileWithLicenseFile(string fileName, string? existingLicense) => DoWithTempDir(async dir =>
    {
        var file = dir / fileName;
        var licenseFile = dir / $"{fileName}.license";
        var bytes = "\uFEFF{}\r\n"u8.ToArray();
        await file.WriteAllBytesAsync(bytes);
        if (existingLicense != null)
            await licenseFile.WriteAllTextAsync(existingLicense);

        await new ReuseFileEntry(file, Licenses, Contributors).UpdateFileContents();

        Assert.Equal(bytes, await file.ReadAllBytesAsync());
        Assert.Equal(
            """
            SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>

            SPDX-License-Identifier: MIT
            """.ReplaceLineEndings("\n"),
            (await licenseFile.ReadAllTextAsync()).TrimEnd());
    });

    [Theory]
    [InlineData("file.json")]
    [InlineData("file.slnx")]
    public Task ExplicitCommenterTakesPriorityOverLicenseFile(string fileName) => DoWithTempDir(async dir =>
    {
        var file = dir / fileName;
        await file.WriteAllTextAsync("content");

        await new ReuseFileEntry(file, Licenses, Contributors).UpdateFileContents(new TestCommenter());

        Assert.Equal("header\ncontent", await file.ReadAllTextAsync());
        Assert.False((dir / $"{fileName}.license").ExistsFile());
    });

    private class TestCommenter : ICommenter
    {
        public string GenerateHeader(
            IEnumerable<CopyrightNotice> copyrightNotices,
            IEnumerable<string> licenseIdentifiers) => "header\n";

        public string RemoveHeader(string currentContent) => currentContent;
    }

    private static Task DoTest(
        string initContent,
        Func<AbsolutePath, ReuseFileEntry> entryGenerator,
        string expectedContent) => DoWithTempDir(async tempDir =>
    {
        var entry = entryGenerator(tempDir);
        await entry.Path.WriteAllTextAsync(initContent);
        await entry.UpdateFileContents();
        var resultContent = await entry.Path.ReadAllTextAsync();
        Assert.Equal(
            expectedContent.ReplaceLineEndings("\n").TrimEnd(),
            resultContent.ReplaceLineEndings("\n").TrimEnd());
    });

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
