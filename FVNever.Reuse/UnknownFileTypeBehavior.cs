// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

using FVNever.Reuse.Commenters;

namespace FVNever.Reuse;

/// <summary>
/// Specifies what <see cref="ReuseFileEntry.UpdateFileContents(UnknownFileTypeBehavior, ICommenter)"/> should do if it
/// doesn't know how to write comments in a file of this type.
/// </summary>
public enum UnknownFileTypeBehavior
{
    /// <summary>Write the header as plain text, without any comment markers.</summary>
    /// <remarks>Note that this may make the file invalid, if its format doesn't allow arbitrary text.</remarks>
    PlainText,

    /// <summary>Throw an exception, and leave the file intact.</summary>
    Error
}
