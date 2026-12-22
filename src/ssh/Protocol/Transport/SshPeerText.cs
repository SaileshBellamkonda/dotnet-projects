// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// Makes text from a peer safe to show or log.
/// </summary>
/// <remarks>
/// <para>
/// Each control character, format character (the bidirectional overrides among them), line and paragraph separator is
/// written as a visible escape, and a backslash is doubled, so that an escape cannot be mistaken for the peer's text.
/// </para>
/// <para>
/// Specification: RFC 4251 section 9.2; RFC 4253 sections 4.2 and 11.
/// </para>
/// </remarks>
public static class SshPeerText
{
	/// <summary>Escapes text for a log record or a syslog message.</summary>
	/// <param name="text">The text from the peer.</param>
	/// <returns>The text with every such character escaped.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public static string ForLog(string text) => Escape(text, keepLayout: false);

	/// <summary>Escapes text for a terminal.</summary>
	/// <param name="text">The text from the peer.</param>
	/// <returns>The text with tab and LF kept, CR LF turned into LF and every other such character escaped.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public static string ForTerminal(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		// A carriage return on its own would let what follows it overwrite the line.
		return Escape(text.Replace("\r\n", "\n", StringComparison.Ordinal), keepLayout: true);
	}

	private static string Escape(string text, bool keepLayout)
	{
		ArgumentNullException.ThrowIfNull(text);
		StringBuilder escaped = new(text.Length);

		Span<char> units = stackalloc char[2];

		foreach (Rune rune in text.EnumerateRunes())
		{
			if (rune.Value == '\\')
			{
				escaped.Append(@"\\");
			}
			else if (!Hides(rune) || (keepLayout && rune.Value is '\t' or '\n'))
			{
				escaped.Append(units[..rune.EncodeToUtf16(units)]);
			}
			else if (rune.IsBmp)
			{
				escaped.Append(CultureInfo.InvariantCulture, $"\\u{rune.Value:x4}");
			}
			else
			{
				escaped.Append(CultureInfo.InvariantCulture, $"\\U{rune.Value:x8}");
			}
		}

		return escaped.ToString();
	}

	// Characters that act on what shows them instead of being seen: they can move, hide or reorder text.
	private static bool Hides(Rune rune) => Rune.GetUnicodeCategory(rune)
		is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
