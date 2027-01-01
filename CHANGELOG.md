<!--
SPDX-FileCopyrightText: 2024-2027 dotnet-reuse contributors <https://github.com/ForNeVeR/dotnet-reuse>

SPDX-License-Identifier: MIT
-->

Changelog
=========
All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased] (3.0.0)
### Changed
- **(Breaking change!)** [#67](https://github.com/ForNeVeR/dotnet-reuse/issues/67): `ReuseFileEntry.UpdateFileContents` now has a required parameter `unknownFileTypeBehavior` that specifies what to do with a file of an unknown type if no `commenter` is passed. Pass `UnknownFileTypeBehavior.PlainText` to keep the old behavior.
- [#65](https://github.com/ForNeVeR/dotnet-reuse/issues/65): `ReuseFileEntry.UpdateFileContents` now always stores the metadata for `.json` and `.slnx` files in the corresponding `.license` files, unless a `commenter` is passed explicitly.
- A `.gitignore` file that is a symbolic link is no longer applied, same as in Git.

### Fixed
- [#68](https://github.com/ForNeVeR/dotnet-reuse/issues/68) – `ReuseDirectory.ReadEntries` and `ReuseFileEntry.UpdateFileContents` now use an existing `.license` file in preference to the original file's header. Thanks to @PureWhite202!
- [#70](https://github.com/ForNeVeR/dotnet-reuse/issues/70): `ReuseFileEntry.UpdateFileContents` now keeps a shebang, an XML declaration, YAML front matter of a Markdown file, a Python encoding declaration, or Dockerfile parser directives at the beginning of the file, and inserts or replaces the header after them.
- `ReuseFileEntry.UpdateFileContents` no longer removes the code that mentions copyright at the beginning of the file, and no longer breaks unrelated multi-line comments there.
- [#69](https://github.com/ForNeVeR/dotnet-reuse/issues/69): `ReuseFileEntry.UpdateFileContents` now keeps the UTF-8 BOM, and no longer corrupts text files in other encodings: they are not modified, and their metadata is stored in the corresponding `.license` files. Thanks to @arthurMPBBY!
- [#71](https://github.com/ForNeVeR/dotnet-reuse/issues/71): `ReuseDirectory.ReadEntries` skips empty files and symbolic links when looking for covered files, while still reading linked metadata. `ReuseFileEntry.UpdateFileContents` refuses to write through a symbolic link to a source file, but still updates linked `.license` files.

### Added
- [#66](https://github.com/ForNeVeR/dotnet-reuse/issues/66): `ReuseFileEntry.UpdateFileContents` now generates proper comments for more file types: `.csproj`, `.fs`, `.fsi`, `.fsproj`, `.fsx`, `.js`, `.props`, `.py`, `.sh`, `.targets`, `.toml`, `.ts`, `.yaml`, and `Dockerfile`.
- [#67](https://github.com/ForNeVeR/dotnet-reuse/issues/67): new enum `UnknownFileTypeBehavior`, to either write the header as plain text or throw an exception if the file type is unknown.

## [2.0.1] - 2026-12-08
### Fixed
- `ReuseFileEntry` and `ReuseCombinedEntry` now compare their license identifiers and copyright notices by contents (in order) in `Equals` and `GetHashCode`, instead of by array reference.

### Changed
- Update the dependencies.

## [2.0.0] - 2026-09-18
### Changed
- Copyright notices are now represented by `CopyrightNotice` class instead of raw strings.
- Update the target framework to .NET 10.

### Added
- `ReuseDirectory.ReadEntries` now supports `REUSE.toml` files. If both `REUSE.toml` and `.reuse/dep5` files are present, the method throws an exception, as the REUSE specification prohibits using both. The `REUSE.toml` files themselves are not listed as entries.
- New methods `CopyrightNotice.YearItem.MergeExpansive` and `CopyrightNotice.YearItem.MergeCompact` to merge year sequences.

## [1.1.0] - 2025-08-24
### Added
- New method `ReuseFileEntry.UpdateFileContents` to apply changes to REUSE metadata kept in a file.

## [1.0.0] - 2025-08-19
### Added
- New classes:
  - `ReuseDirectory` as an entry point to collecting the license data on a repository,
  - `ReuseFileEntry` representing one licensing entry,
  - `ReuseCombinedEntry` representing data merged from different sources.

## [0.0.0] - 2025-08-14
This is the first published version of the package. It doesn't contain any features, serves the purpose of kickstarting the publication system, and to be an anchor for further additions to the package.

[0.0.0]: https://github.com/ForNeVeR/dotnet-reuse/releases/tag/v0.0.0
[1.0.0]: https://github.com/ForNeVeR/dotnet-reuse/compare/v0.0.0...v1.0.0
[1.1.0]: https://github.com/ForNeVeR/dotnet-reuse/compare/v1.0.0...v1.1.0
[2.0.0]: https://github.com/ForNeVeR/dotnet-reuse/compare/v1.1.0...v2.0.0
[2.0.1]: https://github.com/ForNeVeR/dotnet-reuse/compare/v2.0.0...v2.0.1
[Unreleased]: https://github.com/ForNeVeR/dotnet-reuse/compare/v2.0.1...HEAD
