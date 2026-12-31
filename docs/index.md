---
_disableBreadcrumb: true
---

<!--
SPDX-FileCopyrightText: 2024-2026 Friedrich von Never <friedrich@fornever.me>

SPDX-License-Identifier: MIT
-->

dotnet-reuse
============
dotnet-reuse is a .NET library to interact with license information in [REUSE][reuse]-compliant sources.

Example Usage
-------------
The main entry point of the library is [ReuseDirectory.ReadEntries](xref:FVNever.Reuse.ReuseDirectory.ReadEntries(TruePath.AbsolutePath)):
<!-- REUSE-IgnoreStart -->
```csharp
using TruePath;
using FVNever.Reuse;

var repo = AbsolutePath.CurrentWorkingDirectory / "some-repo";
var entries = await ReuseDirectory.ReadEntries(repo);
foreach (var entry in entries)
{
    Console.WriteLine($"- {entry.Path}");
    foreach (var license in entry.LicenseIdentifiers)
        Console.WriteLine($"  - license found: {license}");
    foreach (var copyright in entry.CopyrightNotices)
        Console.WriteLine($"  - copyright found: {copyright}");
}
```
<!-- REUSE-IgnoreEnd -->

To find files that need their first metadata, compare the entry paths with
[ReuseDirectory.ListCoveredFiles](xref:FVNever.Reuse.ReuseDirectory.ListCoveredFiles(TruePath.AbsolutePath)).
This keeps ignored files, license texts and metadata files out of the list.

```csharp
var covered = await ReuseDirectory.ListCoveredFiles(repo);
foreach (var path in covered.Except(entries.Select(entry => entry.Path)))
    Console.WriteLine($"No metadata found for {path}");
```

Read more in [the API documentation][api.index].

[api.index]: api/FVNever.Reuse.yml
[reuse]: https://reuse.software/
