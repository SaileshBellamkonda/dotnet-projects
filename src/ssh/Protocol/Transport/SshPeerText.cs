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
/// The control characters are U+0000 to U+001F and U+007F to U+009F. Each is written as a visible escape.
/// </para>
/// <para>
/// Specification: RFC 4251 section 9.2; RFC 4253 sections 4.2 and 11.
/// </para>
/// </remarks>
public static class SshPeerText
{
	/// <summary>Escapes text for a log record or a syslog message.</summary>
	/// <param name="text">The text from the peer.</param>
	/// <returns>The text with every control character escaped.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public static string ForLog(string text) => Escape(text, keepLayout: false);

	/// <summary>Escapes text for a terminal.</summary>
	/// <param name="text">The text from the peer.</param>
	/// <returns>The text with tab, CR and LF kept and every other control character escaped.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public static string ForTerminal(string text) => Escape(text, keepLayout: true);

	private static string Escape(string text, bool keepLayout)
	{
		ArgumentNullException.ThrowIfNull(text);
		StringBuilder escaped = new(text.Length);

		foreach (char character in text)
		{
			// char.IsControl covers exactly U+0000 to U+001F and U+007F to U+009F.
			if (!char.IsControl(character) || (keepLayout && character is '\t' or '\r' or '\n'))
			{
				escaped.Append(character);
			}
			else
			{
				escaped.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}");
			}
		}

		return escaped.ToString();
	}
}
