// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The grammar of a reason code, which is the only text that a refusal by an approval hook or a command policy carries.
/// </summary>
/// <remarks>
/// <para>
/// A reason code is 1 to 64 characters: lowercase ASCII letters and digits, starting with a letter, with a single <c>.</c>, <c>-</c> or <c>_</c> between two runs of them (<c>approval.denied</c>, <c>change-window.closed</c>).
/// The grammar is what keeps a hook or a policy from putting free text, a host name or a command into the message of an exception, and so into a log: whatever a decision carries, it fits this shape.
/// </para>
/// </remarks>
internal static class ReasonCodes
{
	/// <summary>The longest reason code, in characters.</summary>
	internal const int MAX_LENGTH = 64;

	/// <summary>The reason code of a call to a session write gate or to a connection guard that did not answer within <see cref="NetTillerOptions.GovernanceCallTimeout"/>: one code for both, because the refusal says that a decision could not be had, not which component failed to give it.</summary>
	internal const string TIMED_OUT_CODE = "governance.timeout";

	/// <summary>The message of a reason code outside the grammar; the code is not repeated.</summary>
	internal const string INVALID_MESSAGE = "A reason code must have 1 to 64 characters: lowercase ASCII letters and digits, starting with a letter, with a single '.', '-' or '_' between two runs of them.";

	/// <summary>Checks a reason code against the grammar.</summary>
	/// <param name="reasonCode">The code.</param>
	/// <returns>The same code.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCode"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="reasonCode"/> is outside the grammar; the message is fixed text that does not repeat it.</exception>
	internal static string Check(string? reasonCode)
	{
		ArgumentNullException.ThrowIfNull(reasonCode);

		return IsValid(reasonCode) ? reasonCode : throw new ArgumentException(INVALID_MESSAGE, nameof(reasonCode));
	}

	/// <summary>Gets whether a text is a reason code.</summary>
	/// <param name="value">The text.</param>
	/// <returns><see langword="true"/> when <paramref name="value"/> is inside the grammar.</returns>
	internal static bool IsValid(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		if (value.Length is 0 or > MAX_LENGTH || !char.IsAsciiLetterLower(value[0]))
		{
			return false;
		}

		bool afterSeparator = false;
		foreach (char character in value.AsSpan(1))
		{
			if (char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character))
			{
				afterSeparator = false;
			}
			else if (!afterSeparator && (character is '.' or '-' or '_'))
			{
				afterSeparator = true;
			}
			else
			{
				return false;
			}
		}

		return !afterSeparator;
	}
}
