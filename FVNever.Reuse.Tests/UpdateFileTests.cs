// SPDX-FileCopyrightText: 2025-2027 dotnet-reuse contributors <https://github.com/ForNeVeR/dotnet-reuse>
//
// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using System.Text;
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

    [Theory]
    [InlineData("link.cs")]
    [InlineData("link.json")]
    public Task RefuseUpdateThroughLink(string fileName) => DoWithTempDir(async dir =>
    {
        var target = dir / "target.txt";
        await target.WriteAllTextAsync("original");
        File.CreateSymbolicLink((dir / fileName).Value, "target.txt");

        var entry = new ReuseFileEntry(dir / fileName, Licenses, Contributors);
        await Assert.ThrowsAsync<IOException>(() => entry.UpdateFileContents(UnknownFileTypeBehavior.Error));
        Assert.Equal("original", await target.ReadAllTextAsync());
        Assert.False((dir / $"{fileName}.license").ExistsFile());
    });

    [Theory]
    [InlineData("data.cs", "data.cs")]
    [InlineData("data.json", "data.json")]
    [InlineData("data.cs", "data.cs.license")]
    public Task LicenseFileIsUpdatedThroughLink(string fileName, string entryName) => DoWithTempDir(async dir =>
    {
        var file = dir / fileName;
        var target = dir / "target.txt";
        var licenseFile = dir / $"{fileName}.license";
        await file.WriteAllTextAsync("{}");
        await target.WriteAllTextAsync("SPDX-FileCopyrightText: None\n\nSPDX-License-Identifier: Apache-2.0\n");
        File.CreateSymbolicLink(licenseFile.Value, "target.txt");

        var entry = new ReuseFileEntry(dir / entryName, Licenses, Contributors);
        await entry.UpdateFileContents(UnknownFileTypeBehavior.Error);

        Assert.Equal(PlainTextHeader.TrimEnd(), (await target.ReadAllTextAsync()).TrimEnd());
        Assert.Equal("target.txt", new FileInfo(licenseFile.Value).LinkTarget);
        Assert.Equal("{}", await file.ReadAllTextAsync());
    });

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

    [Fact]
    public Task ByteOrderMarkIsPreserved() => DoWithTempDir(async dir =>
    {
        var entry = new ReuseFileEntry(dir / "file.cs", Licenses, Contributors);
        await entry.Path.WriteAllBytesAsync([..Encoding.UTF8.Preamble, .."// é"u8]);

        // The second update should find the header written by the first one.
        for (var i = 0; i < 2; ++i)
        {
            await entry.UpdateFileContents(UnknownFileTypeBehavior.Error);
            byte[] expected =
            [
                ..Encoding.UTF8.Preamble,
                .."// SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n"u8,
                .."//\n// SPDX-License-Identifier: MIT\n// é"u8
            ];
            Assert.Equal(expected, await entry.Path.ReadAllBytesAsync());
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task FileThatIsNotUtf8IsNotModified(bool useCommenter) => DoWithTempDir(async dir =>
    {
        var file = dir / "file.cs";
        var content = Encoding.Latin1.GetBytes("// é\n");
        await file.WriteAllBytesAsync(content);

        var entry = new ReuseFileEntry(file, Licenses, Contributors);
        await entry.UpdateFileContents(UnknownFileTypeBehavior.Error, useCommenter ? new TestCommenter() : null);

        Assert.Equal(content, await file.ReadAllBytesAsync());
        Assert.Equal(
            """
            SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>

            SPDX-License-Identifier: MIT

            """.ReplaceLineEndings("\n"),
            await (dir / "file.cs.license").ReadAllTextAsync());
    });

    [Theory]
    [InlineData("file.png")]
    [InlineData("file.png.license")]
    public Task LicenseFileThatIsNotUtf8IsNotModified(string fileName) => DoWithTempDir(async dir =>
    {
        await (dir / "file.png").WriteAllBytesAsync([0]);
        var licenseFile = dir / "file.png.license";
        var content = Encoding.Latin1.GetBytes("SPDX-FileCopyrightText: José\n");
        await licenseFile.WriteAllBytesAsync(content);

        var entry = new ReuseFileEntry(dir / fileName, Licenses, Contributors);
        await Assert.ThrowsAnyAsync<Exception>(() => entry.UpdateFileContents(UnknownFileTypeBehavior.Error));

        Assert.Equal(content, await licenseFile.ReadAllBytesAsync());
    });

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
        await entry.UpdateFileContents(UnknownFileTypeBehavior.Error);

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
    [InlineData("file.cs", "SPDX-License-Identifier: Apache-2.0\n")]
    [InlineData("Dockerfile", "")]
    [InlineData("file.unknown", "")]
    public Task UpdateFileWithLicenseFile(string fileName, string? existingLicense) => DoWithTempDir(async dir =>
    {
        var file = dir / fileName;
        var licenseFile = dir / $"{fileName}.license";
        var bytes = "\uFEFF{}\r\n"u8.ToArray(); // BOM and CRLF, to make sure that the file is not rewritten
        await file.WriteAllBytesAsync(bytes);
        if (existingLicense != null)
            await licenseFile.WriteAllTextAsync(existingLicense);

        await new ReuseFileEntry(file, Licenses, Contributors).UpdateFileContents(UnknownFileTypeBehavior.Error);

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
    [InlineData("file.unknown")]
    public Task ExplicitCommenterTakesPriorityOverFileType(string fileName) => DoWithTempDir(async dir =>
    {
        var file = dir / fileName;
        await file.WriteAllTextAsync("content");

        await new ReuseFileEntry(file, Licenses, Contributors).UpdateFileContents(UnknownFileTypeBehavior.Error, new TestCommenter());

        Assert.Equal("header\ncontent", await file.ReadAllTextAsync());
        Assert.False((dir / $"{fileName}.license").ExistsFile());
    });

    [Fact]
    public Task ExistingLicenseFileTakesPriorityOverExplicitCommenter() => DoWithTempDir(async dir =>
    {
        var file = dir / "file.cs";
        await file.WriteAllTextAsync(OldSlashHeader + "class A;");
        await (dir / "file.cs.license").WriteAllTextAsync("SPDX-License-Identifier: Apache-2.0\n");
        var entry = new ReuseFileEntry(file, Licenses, Contributors);

        await entry.UpdateFileContents(UnknownFileTypeBehavior.Error, new TestCommenter());

        Assert.Equal(OldSlashHeader + "class A;", await file.ReadAllTextAsync());
        Assert.Equal(entry, Assert.Single(await ReuseDirectory.ReadEntries(dir)));
    });

    [Theory]
    [InlineData("file.unknown")]
    [InlineData("file")]
    public Task UnknownFileTypeIsUpdatedAsPlainText(string fileName) => DoWithTempDir(async dir =>
    {
        var file = dir / fileName;
        await file.WriteAllTextAsync("content");

        await new ReuseFileEntry(file, Licenses, Contributors).UpdateFileContents(UnknownFileTypeBehavior.PlainText);

        Assert.Equal(PlainTextHeader + "content", await file.ReadAllTextAsync());
        Assert.False((dir / $"{fileName}.license").ExistsFile());
    });

    [Theory]
    [InlineData("file.unknown")]
    [InlineData("file")]
    public Task UnknownFileTypeIsNotModifiedOnError(string fileName) => DoWithTempDir(async dir =>
    {
        var file = dir / fileName;
        await file.WriteAllTextAsync("content");
        var entry = new ReuseFileEntry(file, Licenses, Contributors);

        var exception = await Assert.ThrowsAsync<Exception>(
            () => entry.UpdateFileContents(UnknownFileTypeBehavior.Error));

        Assert.Contains(file.Value, exception.Message);
        Assert.Equal("content", await file.ReadAllTextAsync());
        Assert.False((dir / $"{fileName}.license").ExistsFile());
    });

    [Fact]
    public Task LicenseFileIsNotAnUnknownFileType() => DoWithTempDir(async dir =>
    {
        var file = dir / "file.unknown.license";
        await file.WriteAllTextAsync("SPDX-License-Identifier: Apache-2.0\n");

        await new ReuseFileEntry(file, Licenses, Contributors).UpdateFileContents(UnknownFileTypeBehavior.Error);

        Assert.Equal(PlainTextHeader, await file.ReadAllTextAsync());
    });

    private const string PlainTextHeader =
        "SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n\nSPDX-License-Identifier: MIT\n";
    private const string HashHeader =
        "# SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n#\n# SPDX-License-Identifier: MIT\n";
    private const string SlashHeader =
        "// SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n//\n// SPDX-License-Identifier: MIT\n";
    private const string XmlHeader =
        "<!--\nSPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n\nSPDX-License-Identifier: MIT\n-->\n";

    private const string CssHeader =
        "/*\nSPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n\nSPDX-License-Identifier: MIT\n*/\n";

    private const string OldHashHeader = "# SPDX-FileCopyrightText: None\n#\n# SPDX-License-Identifier: Apache-2.0\n";
    private const string OldSlashHeader = "// SPDX-FileCopyrightText: None\n//\n// SPDX-License-Identifier: Apache-2.0\n";
    private const string OldXmlHeader = "<!--\nSPDX-FileCopyrightText: None\n\nSPDX-License-Identifier: Apache-2.0\n-->\n";

    private const string OldCssHeader = "/*\nSPDX-FileCopyrightText: None\n\nSPDX-License-Identifier: Apache-2.0\n*/\n";
    private const string OldPlainTextHeader = "SPDX-FileCopyrightText: None\n\nSPDX-License-Identifier: Apache-2.0\n";

    private const string FrontMatter = "---\ntitle: x\n---\n";
    private const string DockerDirectives = "# syntax=docker/dockerfile:1\n# Escape = `\n";

    [Theory]
    // Shebang:
    [InlineData("file.sh", "#!/bin/sh\necho", "#!/bin/sh\n" + HashHeader + "echo")]
    [InlineData("file.sh", "#!/bin/sh\n\necho", "#!/bin/sh\n" + HashHeader + "\necho")]
    [InlineData("file.sh", "#!/bin/sh\n# Comment\necho", "#!/bin/sh\n" + HashHeader + "# Comment\necho")]
    [InlineData("file.sh", "#!/bin/sh\n" + OldHashHeader + "\necho", "#!/bin/sh\n" + HashHeader + "\necho")]
    [InlineData("file.sh", "#!/bin/sh\n\n" + OldHashHeader + "\necho", "#!/bin/sh\n\n" + HashHeader + "\necho")]
    [InlineData("file.sh", "#!/bin/sh", "#!/bin/sh\n" + HashHeader)]
    [InlineData("file.py", "#!/usr/bin/python\npass", "#!/usr/bin/python\n" + HashHeader + "pass")]
    [InlineData("file.fsx", "#!/bin/fsx\n()", "#!/bin/fsx\n" + SlashHeader + "()")]
    [InlineData("file.fsx", "#!/bin/fsx\n\n" + OldSlashHeader + "()", "#!/bin/fsx\n\n" + SlashHeader + "()")]
    // XML declaration:
    [InlineData("file.svg", "<?xml version=\"1.0\"?>\n<svg/>", "<?xml version=\"1.0\"?>\n" + XmlHeader + "<svg/>")]
    [InlineData("file.svg", "<?xml version=\"1.0\"?>\n" + OldXmlHeader + "<svg/>", "<?xml version=\"1.0\"?>\n" + XmlHeader + "<svg/>")]
    [InlineData("file.csproj", "<?xml version=\"1.0\"?>\n\n" + OldXmlHeader + "<a/>", "<?xml version=\"1.0\"?>\n\n" + XmlHeader + "<a/>")]
    [InlineData("file.xml", "<?xml version=\"1.0\"?><a/>", "<?xml version=\"1.0\"?>\n" + XmlHeader + "<a/>")]
    [InlineData("file.xml", "<?xml\n  version=\"1.0\"\n?>\n<a/>", "<?xml\n  version=\"1.0\"\n?>\n" + XmlHeader + "<a/>")]
    // YAML front matter:
    [InlineData("file.md", FrontMatter + "text", FrontMatter + XmlHeader + "text")]
    [InlineData("file.md", FrontMatter + "\ntext", FrontMatter + XmlHeader + "\ntext")]
    [InlineData("file.md", "---\ntitle: x\n...\ntext", "---\ntitle: x\n...\n" + XmlHeader + "text")]
    [InlineData("file.md", FrontMatter + OldXmlHeader + "\ntext", FrontMatter + XmlHeader + "\ntext")]
    [InlineData("file.md", FrontMatter + "\n" + OldXmlHeader + "\ntext", FrontMatter + "\n" + XmlHeader + "\ntext")]
    [InlineData("file.md", "---\n" + OldHashHeader + "\ntitle: x\n---\ntext", "---\n" + HashHeader + "\ntitle: x\n---\ntext")]
    // Parser directives:
    [InlineData("Dockerfile", DockerDirectives + "FROM a", DockerDirectives + HashHeader + "FROM a")]
    [InlineData("Dockerfile", DockerDirectives + "\n" + OldHashHeader + "FROM a", DockerDirectives + "\n" + HashHeader + "FROM a")]
    [InlineData("Dockerfile", "# check=skip=all\nFROM a", "# check=skip=all\n" + HashHeader + "FROM a")]
    [InlineData("Dockerfile", "#!/bin/x\n# syntax=a\nFROM a", "#!/bin/x\n# syntax=a\n" + HashHeader + "FROM a")]
    // Python encoding declaration:
    [InlineData("file.py", "# -*- coding: utf-8 -*-\npass", "# -*- coding: utf-8 -*-\n" + HashHeader + "pass")]
    [InlineData("file.py", "#!/bin/py\n# coding=utf-8\n" + OldHashHeader + "pass", "#!/bin/py\n# coding=utf-8\n" + HashHeader + "pass")]
    public Task PrologIsPreserved(string fileName, string initContent, string expectedContent) =>
        DoTestWithTwoUpdates(fileName, initContent, expectedContent);

    [Theory]
    [InlineData("file.sh", "#!/bin/sh\n\n# SPDX-License-Identifier: X\necho", "#!/bin/sh\n\n" + HashHeader + "echo")]
    [InlineData("file.xml", "<?xml version=\"1.0\"?>\n<a/>", "<?xml version=\"1.0\"?>\n" + XmlHeader + "<a/>")]
    [InlineData("file.xml", "<?xml version=\"1.0\"?><a/>\n", "<?xml version=\"1.0\"?>\n" + XmlHeader + "<a/>\n")]
    [InlineData("file.md", FrontMatter + "text", FrontMatter + XmlHeader + "text")]
    [InlineData("file.md", "---\n" + OldHashHeader + "title: x\n---\ntext\n", "---\n" + HashHeader + "title: x\n---\ntext\n")]
    // A comment block that is only partially removed:
    [InlineData("file.xml", "<!-- Copyright 2020 X\nText -->\n<a/>\n", XmlHeader + "<!--\nText -->\n<a/>\n")]
    [InlineData("file.css", "/* Copyright 2020 X\nText */\na {}\n", CssHeader + "/*\nText */\na {}\n")]
    [InlineData("file.cs", OldSlashHeader + "\nclass A;\n", SlashHeader + "\nclass A;\n")]
    [InlineData("file.png.license", "SPDX-License-Identifier: X\n", PlainTextHeader)]
    public Task WindowsLineEndingsArePreserved(string fileName, string initContent, string expectedContent) =>
        DoTestWithTwoUpdates(fileName, ToWindowsLineEndings(initContent), ToWindowsLineEndings(expectedContent));

    [Theory]
    [InlineData("a\r\nb\nc\n", true)]
    [InlineData("a\nb\r\nc\r\n", false)]
    [InlineData("a\rb\u2028c\f", false)]
    [InlineData("a", false)]
    public Task HeaderUsesFirstLineEndingOfFile(string content, bool isWindowsLineEnding) =>
        DoTestWithTwoUpdates(
            "file.cs",
            content,
            (isWindowsLineEnding ? ToWindowsLineEndings(SlashHeader) : SlashHeader) + content);

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public Task HeaderFromCustomCommenterUsesLineEndingsOfFile(string newLine) => DoWithTempDir(async dir =>
    {
        var file = dir / "file.cs";
        await file.WriteAllTextAsync($"content{newLine}");
        var entry = new ReuseFileEntry(file, Licenses, Contributors);

        // The second update should find the header written by the first one.
        for (var i = 0; i < 2; ++i)
        {
            await entry.UpdateFileContents(UnknownFileTypeBehavior.Error, new TestCommenter());
            Assert.Equal($"header{newLine}content{newLine}", await file.ReadAllTextAsync());
        }
    });

    public static TheoryData<string, string, string, string, bool> FileEnds()
    {
        var data = new TheoryData<string, string, string, string, bool>();
        (string FileName, string OldHeader, string Header)[] fileTypes =
        [
            ("file.cs", OldSlashHeader, SlashHeader),
            ("file.xml", OldXmlHeader, XmlHeader),
            ("file.css", OldCssHeader, CssHeader),
            ("file.txt", OldPlainTextHeader, PlainTextHeader)
        ];
        foreach (var (fileName, oldHeader, header) in fileTypes)
        foreach (var existingHeader in new[] { "", oldHeader })
        foreach (var content in new[] { "", "\n", "\n\n\n", "content", "content\n", "content\n\n\n" })
        foreach (var useWindowsLineEndings in new[] { false, true })
        {
            // No line endings to detect in such a file:
            if (useWindowsLineEndings && !(existingHeader + content).Contains('\n')) continue;
            data.Add(fileName, existingHeader, header, content, useWindowsLineEndings);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(FileEnds))]
    public Task EndOfFileIsPreserved(string fileName, string oldHeader, string header, string content, bool useWindowsLineEndings)
    {
        var initContent = oldHeader + content;
        var expectedContent = header + content;
        return useWindowsLineEndings
            ? DoTestWithTwoUpdates(fileName, ToWindowsLineEndings(initContent), ToWindowsLineEndings(expectedContent))
            : DoTestWithTwoUpdates(fileName, initContent, expectedContent);
    }

    [Theory]
    [InlineData("file.cs", "// SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n")]
    [InlineData("file.xml", "<!--\nSPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n-->\n")]
    [InlineData("file.txt", "SPDX-FileCopyrightText: Friedrich von Never <friedrich@fornever.me>\n")]
    public Task HeaderWithoutLicensesIsStable(string fileName, string header) =>
        DoTestWithTwoUpdates(fileName, "content\n", header + "content\n", licenses: []);

    [Theory]
    [InlineData("file.cs", "// SPDX-License-Identifier: MIT\n")]
    [InlineData("file.xml", "<!--\nSPDX-License-Identifier: MIT\n-->\n")]
    [InlineData("file.txt", "SPDX-License-Identifier: MIT\n")]
    public Task HeaderWithoutCopyrightsIsStable(string fileName, string header) =>
        DoTestWithTwoUpdates(fileName, "content\n", header + "content\n", contributors: []);

    [Theory]
    [InlineData("file.sh", "#!/bin/sh")]
    [InlineData("file.sh", "#!/bin/sh\ncontent\n")]
    [InlineData("file.xml", "<a/>\n")]
    [InlineData("file.txt", "")]
    public Task EmptyMetadataDoesNotChangeFile(string fileName, string content) =>
        DoTestWithTwoUpdates(fileName, content, content, licenses: [], contributors: []);

    [Theory]
    [InlineData("file.xml", "<?xml-stylesheet href=\"a\"?>\n<a/>")]
    [InlineData("file.xml", "<?xml")]
    [InlineData("file.xml", "<?xml version=\"1.0\"\n<a/>")]
    [InlineData("file.md", "---\nthematic break")]
    [InlineData("file.md", "Title\n# SPDX-License-Identifier: explained\ntext")]
    [InlineData("Dockerfile", "# Comment\nFROM a")]
    public Task HeaderIsPutFirstIfThereIsNoProlog(string fileName, string content) =>
        DoTestWithTwoUpdates(fileName, content, (fileName == "Dockerfile" ? HashHeader : XmlHeader) + content);

    [Theory]
    // Copyright mentioned outside of comments:
    [InlineData("file.sh", "", "echo \"Copyright 2020 X\"\necho", HashHeader)]
    [InlineData("file.sh", "#!/bin/sh\n", "echo \"Copyright 2020 X\"\necho", HashHeader)]
    [InlineData("file.sh", "#!/bin/sh\n", "\necho 'SPDX-License-Identifier: X'", HashHeader)]
    [InlineData("file.js", "#!/bin/js\n", "console.log('Copyright 2020 X')", SlashHeader)]
    [InlineData("file.svg", "", "<svg><desc>© X</desc></svg>", XmlHeader)]
    [InlineData("file.svg", "<?xml version=\"1.0\"?>\n", "<svg><desc>© X</desc></svg>", XmlHeader)]
    [InlineData("file.svg", "<?xml version=\"1.0\"?>\n", "<!-- © X --><svg/><!-- end -->", XmlHeader)]
    [InlineData("file.md", FrontMatter, "\n# Copyright policy\ntext", XmlHeader)]
    [InlineData("file.md", "---\nfooter: © X\n---\n", "text", XmlHeader)]
    [InlineData("file.md", "---\n", "footer: © X\n---\ntext", HashHeader, OldHashHeader)]
    // Unrelated comments:
    [InlineData("file.xml", "", "<!--\nComment\n-->\n<a/>", XmlHeader)]
    [InlineData("file.xml", "", "<!--\nComment\n-->\n<a/>", XmlHeader, OldXmlHeader)]
    [InlineData("file.xml", "<?xml version=\"1.0\"?>\n", "<!--\nComment\n-->\n<a/>", XmlHeader)]
    [InlineData("file.css", "", "/*\nComment\n*/\na {}", CssHeader)]
    public Task UnrelatedContentIsPreserved(
        string fileName,
        string prolog,
        string content,
        string header,
        string oldHeader = "") =>
        DoTestWithTwoUpdates(fileName, prolog + oldHeader + content, prolog + header + content);

    [Theory]
    [InlineData("<!-- SPDX-License-Identifier: X -->\n<a/>", "<a/>")]
    [InlineData("<!-- SPDX-FileCopyrightText: X\nSPDX-License-Identifier: X -->\n<a/>", "<a/>")]
    [InlineData("<!--\nSPDX-License-Identifier: X\n\nText\n-->\n<a/>", "<!--\n\nText\n-->\n<a/>")]
    [InlineData("<!-- Copyright 2020 X\nText -->\n<a/>", "<!--\nText -->\n<a/>")]
    public Task HeaderIsRemovedFromXmlComment(string initContent, string expectedRest) =>
        DoTestWithTwoUpdates("file.xml", initContent, XmlHeader + expectedRest);

    [Theory]
    [InlineData("file.cs", "/* SPDX-License-Identifier: X */\nclass A;", SlashHeader + "class A;")]
    [InlineData("file.cs", "/* Copyright 2020 X */ class A;", SlashHeader + "/* Copyright 2020 X */ class A;")]
    public Task OneLineBlockCommentIsReplacedOnlyIfItIsTheWholeLine(string fileName, string initContent, string expectedContent) =>
        DoTestWithTwoUpdates(fileName, initContent, expectedContent);

    [Theory]
    [InlineData("file.xml", "<!--", "-->")]
    [InlineData("file.md", "<!--", "-->")]
    [InlineData("file.css", "/*", "*/")]
    public Task EntryReadFromOneLineCommentsIsWrittenBack(string fileName, string start, string end) => DoWithTempDir(async dir =>
    {
        var file = dir / fileName;
        await file.WriteAllTextAsync(
            $"{start} SPDX-FileCopyrightText: 2020 X {end}\n{start} SPDX-License-Identifier: MIT {end}\ncontent");

        // The second pass checks that reading and writing back our own output changes nothing.
        for (var i = 0; i < 2; ++i)
        {
            var entry = await ReuseFileEntry.ReadFromFile(file);
            await entry!.UpdateFileContents(UnknownFileTypeBehavior.Error);
            Assert.Equal(
                $"{start}\nSPDX-FileCopyrightText: 2020 X\n\nSPDX-License-Identifier: MIT\n{end}\ncontent",
                await file.ReadAllTextAsync());
        }
    });

    private static Task DoTestWithTwoUpdates(
        string fileName,
        string initContent,
        string expectedContent,
        ImmutableArray<string>? licenses = null,
        ImmutableArray<CopyrightNotice>? contributors = null) => DoWithTempDir(async dir =>
    {
        var entry = new ReuseFileEntry(dir / fileName, licenses ?? Licenses, contributors ?? Contributors);
        await entry.Path.WriteAllTextAsync(initContent);

        // The second update should find the header written by the first one.
        for (var i = 0; i < 2; ++i)
        {
            await entry.UpdateFileContents(UnknownFileTypeBehavior.Error);
            Assert.Equal(expectedContent, await entry.Path.ReadAllTextAsync());
        }
    });

    private static string ToWindowsLineEndings(string content) => content.Replace("\n", "\r\n");

    private class TestCommenter : ICommenter
    {
        public string GenerateHeader(
            IEnumerable<CopyrightNotice> copyrightNotices,
            IEnumerable<string> licenseIdentifiers) => "header\n";

        public string RemoveHeader(string currentContent)
        {
            foreach (var header in new[] { "header\n", "header\r\n" })
            {
                if (currentContent.StartsWith(header, StringComparison.Ordinal))
                    return currentContent[header.Length..];
            }

            return currentContent;
        }
    }

    private static Task DoTest(
        string initContent,
        Func<AbsolutePath, ReuseFileEntry> entryGenerator,
        string expectedContent) => DoWithTempDir(async tempDir =>
    {
        var entry = entryGenerator(tempDir);
        await entry.Path.WriteAllTextAsync(initContent);
        await entry.UpdateFileContents(UnknownFileTypeBehavior.Error);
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
