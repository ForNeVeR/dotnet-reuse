// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

using TruePath;
using TruePath.SystemIo;

namespace FVNever.Reuse.Tests;

// REUSE-IgnoreStart
public class ReuseFileEntryTests
{
    [Fact]
    public async Task ContributorsAreCollectedInOrder()
    {
        var entry = await ParseFileEntry($"""
            // SPDX-FileCopyrightText: 2026 Example
            // SPDX-FileContributor:  Eve <eve@example.org>
            // REUSE-{"IgnoreStart"}
            // SPDX-FileContributor: Ignored
            // REUSE-{"IgnoreEnd"}
            // SPDX-FileContributor: Copyright Team
            // SPDX-License-Identifier: MIT
            """);

        Assert.NotNull(entry);
        Assert.Equal(["Eve <eve@example.org>", "Copyright Team"], entry.Contributors);
        Assert.Equal("2026 Example", Assert.Single(entry.CopyrightNotices).FullText);
        Assert.Equal("MIT", Assert.Single(entry.LicenseIdentifiers));
    }

    [Fact]
    public async Task ContributorsAloneAreMetadata()
    {
        var entry = await ParseFileEntry("SPDX-FileContributor: Example: Europe  ");

        Assert.NotNull(entry);
        Assert.Equal("Example: Europe", Assert.Single(entry.Contributors));
        Assert.Empty(entry.CopyrightNotices);
        Assert.Empty(entry.LicenseIdentifiers);
    }

    [Theory]
    [InlineData("SPDX-FileContributor:   ")]
    [InlineData("SPDX-FileContributor Example")]
    public async Task EmptyOrMalformedContributorIsIgnored(string content)
    {
        Assert.Null(await ParseFileEntry(content));
    }

    [Theory]
    [InlineData("SPDX-FileCopyrightText: frob", "frob")]
    [InlineData("Copyright (C) frob", "frob")]
    [InlineData("Copyright © frob", "frob")]
    [InlineData("© © © frob", "frob")]
    [InlineData("SPDX-FileCopyrightText: (C) © (C) frob", "frob")]
    [InlineData("Copyright ©", "")]
    [InlineData("Copyright 3M Company", "3M Company")]
    public async Task NameIsParsedCorrectly(string fileContent, string holderName)
    {
        var notice = await ParseCopyrightNotice(fileContent);
        Assert.Equal(holderName, notice.HolderName);
    }

    [Theory]
    [InlineData("SPDX-FileCopyrightText frob")]
    [InlineData("Copyright")]
    public async Task InvalidCopyrightIsNotParsed(string fileContent)
    {
        var content = await ParseFileEntry(fileContent);
        Assert.Null(content);
    }

    [Fact]
    public async Task YearsGetParsedCorrectly()
    {
        var copyright = await ParseCopyrightNotice("Copyright 2022-2023, 2025 Friedrich von Never");
        Assert.Equal([
            new CopyrightNotice.YearItem.YearRange(2022, 2023),
            new CopyrightNotice.YearItem.SingleYear(2025)
        ], copyright.Years);
    }

    [Fact]
    public async Task OptionalCopyrightSignIsKeptInFullText()
    {
        var copyright = await ParseCopyrightNotice("Copyright (C) 2026 Foo");
        Assert.Equal("(C) 2026 Foo", copyright.FullText);
        Assert.Equal([new CopyrightNotice.YearItem.SingleYear(2026)], copyright.Years);
        Assert.Equal("Foo", copyright.HolderName);
    }

    [Fact]
    public async Task YearsFailOnBrokenSeparators()
    {
        var copyright = await ParseCopyrightNotice("Copyright 2022-2023,, 2025 Friedrich von Never");
        Assert.Equal([
            new CopyrightNotice.YearItem.YearRange(2022, 2023)
        ], copyright.Years);
        Assert.Equal(",, 2025 Friedrich von Never", copyright.HolderName);
    }

    [Fact]
    public async Task ContactAddressIsParsedCorrectly()
    {
        var copyright = await ParseCopyrightNotice(
            "SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>");
        Assert.Equal([new CopyrightNotice.YearItem.SingleYear(2026)], copyright.Years);
        Assert.Equal("Friedrich von Never", copyright.HolderName);
        Assert.Equal("friedrich@fornever.me", copyright.ContactAddress);
    }

    [Theory]
    [InlineData("Copyright frob <frob@example.com", "frob <frob@example.com")]
    [InlineData("Copyright frob <frob@example.com> trailing", "frob <frob@example.com> trailing")]
    [InlineData("Copyright frob <frob<@example.com>", "frob <frob<@example.com>")]
    public async Task CorruptedContactAddressIsPartOfName(string fileContent, string holderName)
    {
        var copyright = await ParseCopyrightNotice(fileContent);
        Assert.Equal(holderName, copyright.HolderName);
        Assert.Null(copyright.ContactAddress);
    }

    private static readonly AbsolutePath Root = Temporary.SystemTempDirectory();

    private static ReuseFileEntry Entry(
        string path = "a.cs",
        string[]? licenses = null,
        string[]? copyrights = null) =>
        new(
            Root / path,
            [..licenses ?? ["MIT", "Apache-2.0"]],
            [..(copyrights ?? ["SPDX-FileCopyrightText: 2026 Foo", "SPDX-FileCopyrightText: 2025 Bar"])
                .Select(CopyrightNotice.Parse)]);

    [Fact]
    public void ContributorsAreComparedByValueInOrder()
    {
        var entry = Entry() with { Contributors = ["A", "B"] };
        var equal = Entry() with { Contributors = ["A", "B"] };

        Assert.Equal(entry, equal);
        Assert.Equal(entry.GetHashCode(), equal.GetHashCode());
        Assert.NotEqual(entry, Entry() with { Contributors = ["B", "A"] });
        Assert.NotEqual(entry, Entry());
    }

    [Fact]
    public void EntriesWithSameContentsAreEqual()
    {
        var a = Entry();
        var b = Entry();

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void EntriesWithDifferentPathsAreNotEqual()
    {
        Assert.NotEqual(Entry(path: "a.cs"), Entry(path: "b.cs"));
    }

    [Fact]
    public void EntriesWithDifferentLicensesAreNotEqual()
    {
        Assert.NotEqual(Entry(licenses: ["MIT"]), Entry(licenses: ["Apache-2.0"]));
        Assert.NotEqual(Entry(licenses: ["MIT"]), Entry(licenses: ["MIT", "Apache-2.0"]));
    }

    [Fact]
    public void EntriesWithDifferentCopyrightsAreNotEqual()
    {
        Assert.NotEqual(
            Entry(copyrights: ["SPDX-FileCopyrightText: 2026 Foo"]),
            Entry(copyrights: ["SPDX-FileCopyrightText: 2026 Bar"]));
    }

    [Fact]
    public void EntryEqualityIsOrderSensitive()
    {
        Assert.NotEqual(Entry(licenses: ["MIT", "Apache-2.0"]), Entry(licenses: ["Apache-2.0", "MIT"]));
        Assert.NotEqual(
            Entry(copyrights: ["SPDX-FileCopyrightText: Foo", "SPDX-FileCopyrightText: Bar"]),
            Entry(copyrights: ["SPDX-FileCopyrightText: Bar", "SPDX-FileCopyrightText: Foo"]));
    }

    [Fact]
    public void EntriesWithDefaultArraysAreHandled()
    {
        var path = Root / "a.cs";
        var a = new ReuseFileEntry(path, default, default);
        var b = new ReuseFileEntry(path, default, default);
        var empty = new ReuseFileEntry(path, [], []);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, empty);
        Assert.NotEqual(empty, a);
    }

    [Fact]
    public void EqualEntriesAreDeduplicatedInHashSet()
    {
        var set = new HashSet<ReuseFileEntry> { Entry(), Entry(), Entry(path: "b.cs") };
        Assert.Equal(2, set.Count);
    }

    private static async Task<ReuseFileEntry?> ParseFileEntry(string content)
    {
        var file = Temporary.CreateTempFile();
        try
        {
            await file.WriteAllTextAsync(content, TestContext.Current.CancellationToken);
            return await ReuseFileEntry.ReadFromFile(file);
        }
        finally
        {
            file.Delete();
        }
    }

    private static async Task<CopyrightNotice> ParseCopyrightNotice(string content)
    {
        var data = await ParseFileEntry(content);
        Assert.NotNull(data);
        return data.CopyrightNotices.Single();
    }
}
// REUSE-IgnoreEnd
