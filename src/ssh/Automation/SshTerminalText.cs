// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Ssh.Automation;

/// <summary>
/// Makes text of a peer safe to show on a terminal or to write to a log.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 5424 section 8.2.
/// </para>
/// </remarks>
public static class SshTerminalText
{
	/// <summary>Writes every control character of a text in a visible form.</summary>
	/// <param name="text">The text.</param>
	/// <returns>
	/// The text with each C0, DEL and C1 character but line feed and tab written as <c>\x</c> and two lower case
	/// hexadecimal digits.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public static string Escape(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		StringBuilder escaped = new(text.Length);

		foreach (char character in text)
		{
			if (char.IsControl(character) && character is not ('\n' or '\t'))
			{
				escaped.Append(CultureInfo.InvariantCulture, $"\\x{(int)character:x2}");
			}
			else
			{
				escaped.Append(character);
			}
		}

		return escaped.ToString();
	}
}
