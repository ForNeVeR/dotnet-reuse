// SPDX-FileCopyrightText: 2027 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

namespace FVNever.Reuse.Commenters;

internal static class LineEndings
{
    /// <summary>
    /// Returns the first line ending used in the <paramref name="content"/>, or <c>\n</c> if there are none.
    /// </summary>
    public static string Detect(string content)
    {
        var index = content.IndexOf('\n');
        return index > 0 && content[index - 1] == '\r' ? "\r\n" : "\n";
    }

    /// <summary>Replaces all the line endings in the <paramref name="text"/>.</summary>
    /// <remarks>
    /// Unlike <see cref="string.ReplaceLineEndings(string)"/>, doesn't touch the other characters that Unicode considers
    /// line breaks, such as a form feed.
    /// </remarks>
    public static string Convert(string text, string newLine) => text.Replace("\r\n", "\n").Replace("\n", newLine);
}
