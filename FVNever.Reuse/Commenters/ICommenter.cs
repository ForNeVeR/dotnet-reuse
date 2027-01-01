// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

namespace FVNever.Reuse.Commenters;

/// <summary>Entity that manages metadata comments in a text file.</summary>
public interface ICommenter
{
    /// <summary>
    /// Generate a string with metadata information that will be inserted at the beginning of the file.
    /// </summary>
    /// <param name="copyrightNotices">The copyright notice collection.</param>
    /// <param name="licenseIdentifiers">The license identifier collection.</param>
    /// <returns>
    /// Resulting string, ending with a newline. It may use any line endings: they will be converted to the ones used in
    /// the file being updated.
    /// </returns>
    string GenerateHeader(IEnumerable<CopyrightNotice> copyrightNotices, IEnumerable<string> licenseIdentifiers);

    /// <summary>Remove metadata information from the file contents.</summary>
    /// <param name="currentContent">
    /// Current file contents, with the original line endings of the file. This means that the header previously generated
    /// by this commenter may have line endings different from the ones returned by <see cref="GenerateHeader"/>, and the
    /// implementation should recognize it with either <c>\n</c> or <c>\r\n</c>.
    /// </param>
    /// <returns>File contents without metadata information.</returns>
    string RemoveHeader(string currentContent);
}
