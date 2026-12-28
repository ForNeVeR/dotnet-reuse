// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

using TruePath;

namespace FVNever.Reuse.Tests;

// REUSE-IgnoreStart
public class ReuseCombinedEntryTests
{
    private static readonly AbsolutePath Root = Temporary.SystemTempDirectory();

    private static ReuseCombinedEntry Entry(string[]? licenses = null, string[]? copyrights = null) =>
        new(
            [..licenses ?? ["MIT", "Apache-2.0"]],
            [..(copyrights ?? ["SPDX-FileCopyrightText: 2026 Foo", "SPDX-FileCopyrightText: 2025 Bar"])
                .Select(CopyrightNotice.Parse)]);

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
        var a = new ReuseCombinedEntry(default, default);
        var b = new ReuseCombinedEntry(default, default);
        var empty = new ReuseCombinedEntry([], []);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, empty);
        Assert.NotEqual(empty, a);
    }

    [Fact]
    public void EqualEntriesAreDeduplicatedInHashSet()
    {
        var set = new HashSet<ReuseCombinedEntry> { Entry(), Entry(), Entry(licenses: ["MIT"]) };
        Assert.Equal(2, set.Count);
    }

    [Fact]
    public void CombineEntriesDeduplicatesContributorsInRelativePathOrder()
    {
        var combined = ReuseFileEntry.CombineEntries(Root, [
            new ReuseFileEntry(Root / "b.cs", [], []) { Contributors = ["B", "C"] },
            new ReuseFileEntry(Root / "a.cs", [], []) { Contributors = ["B", "A"] }
        ]);

        var expected = new ReuseCombinedEntry([], []) { Contributors = ["B", "A", "C"] };
        Assert.Equal(["B", "A", "C"], combined.Contributors);
        Assert.Equal(expected, combined);
        Assert.Equal(expected.GetHashCode(), combined.GetHashCode());
        Assert.NotEqual(expected with { Contributors = ["A", "B", "C"] }, combined);
    }

    [Fact]
    public void CombineEntriesDeduplicatesInRelativePathOrder()
    {
        var entries = new[]
        {
            new ReuseFileEntry(
                Root / "b.cs",
                ["Apache-2.0", "MIT"],
                [CopyrightNotice.Parse("SPDX-FileCopyrightText: Bar"), CopyrightNotice.Parse("SPDX-FileCopyrightText: Foo")]),
            new ReuseFileEntry(
                Root / "a.cs",
                ["MIT"],
                [CopyrightNotice.Parse("SPDX-FileCopyrightText: Foo")])
        };

        var combined = ReuseFileEntry.CombineEntries(Root, entries);

        Assert.Equal(
            Entry(
                licenses: ["MIT", "Apache-2.0"],
                copyrights: ["SPDX-FileCopyrightText: Foo", "SPDX-FileCopyrightText: Bar"]),
            combined);
    }
}
// REUSE-IgnoreEnd
