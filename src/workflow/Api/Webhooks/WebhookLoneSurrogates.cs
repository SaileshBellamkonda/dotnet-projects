// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>
/// Replaces the escaped halves of surrogate pairs that stand alone in a JSON body with the escape of U+FFFD.
/// </summary>
/// <remarks>
/// JSON allows such an escape, which a sender that cuts a text inside an emoji writes, but no text can hold what it stands for:
/// reading or writing that value or property name throws. Both escapes have the same length, so nothing else of the body moves.
/// </remarks>
internal static class WebhookLoneSurrogates
{
	/// <summary>The length of an escape of one UTF-16 code unit, as <c>\uD800</c>.</summary>
	private const int ESCAPE_LENGTH = 6;

	/// <summary>Replaces every lone surrogate escape of a body.</summary>
	/// <param name="json">The body as sent, which is left as it is: the signature and the delivery key are over these bytes.</param>
	/// <returns>The body itself, or a changed copy of it when it holds a lone surrogate escape.</returns>
	public static ReadOnlySpan<byte> Replace(ReadOnlySpan<byte> json)
	{
		byte[]? copy = null;
		int index = 0;
		while (index < json.Length)
		{
			int found = json[index..].IndexOf((byte)'\\');
			if (found < 0)
			{
				break;
			}

			index += found;
			if (!TryReadEscape(json[index..], out char unit))
			{
				// Another escape, taken whole so that an escaped backslash does not start one.
				index += 2;
			}
			else if (!char.IsSurrogate(unit))
			{
				index += ESCAPE_LENGTH;
			}
			else if (char.IsHighSurrogate(unit) && TryReadEscape(json[(index + ESCAPE_LENGTH)..], out char next) && char.IsLowSurrogate(next))
			{
				index += 2 * ESCAPE_LENGTH;
			}
			else
			{
				copy ??= json.ToArray();
				"FFFD"u8.CopyTo(copy.AsSpan(index + 2));
				index += ESCAPE_LENGTH;
			}
		}

		return copy is null ? json : copy;
	}

	private static bool TryReadEscape(ReadOnlySpan<byte> text, out char unit)
	{
		unit = default;
		if (text.Length < ESCAPE_LENGTH || text[0] != '\\' || text[1] != 'u'
			|| !Utf8Parser.TryParse(text[2..ESCAPE_LENGTH], out ushort value, out int consumed, 'x') || consumed != ESCAPE_LENGTH - 2)
		{
			return false;
		}

		unit = (char)value;
		return true;
	}
}
