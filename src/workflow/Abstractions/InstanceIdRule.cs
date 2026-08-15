// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Workflow;

/// <summary>
/// The one rule for what a workflow instance id, an entity name and an entity key may hold.
/// </summary>
/// <remarks>
/// <para>
/// A value is 1 to <see cref="MAXIMUM_LENGTH"/> UTF-16 code units, each character a Unicode letter (categories
/// <c>Lu</c>, <c>Ll</c>, <c>Lt</c>, <c>Lm</c> and <c>Lo</c>), a combining mark (<c>Mn</c>, <c>Mc</c> and <c>Me</c>), a
/// decimal digit (<c>Nd</c>), or one of <c>-</c>, <c>_</c>, <c>:</c> and <c>@</c>. The set holds no <c>/</c>,
/// <c>\</c>, <c>%</c>, <c>.</c>, space or control character, so an id is safe in a URL path segment, a log line and a
/// file name. Length is counted in UTF-16 units, as every other length check of the engine does; PostgreSQL counts code
/// points, which is never more, so a value accepted here is accepted by the database.
/// </para>
/// <para>
/// An entity name follows the same rule, holds no <c>@</c> and is at most <see cref="MAXIMUM_ENTITY_NAME_LENGTH"/> long, so
/// that an id with a key still fits; an entity key follows it with <c>@</c> allowed. An id in
/// the <c>@name@key</c> form (see <see cref="EntityInstanceId"/>) also needs a non-empty name and a non-empty key, and the
/// composed id is held to <see cref="MAXIMUM_LENGTH"/> as a whole.
/// </para>
/// <para>
/// A reason names the field and states the rule. It never repeats the value, which may hold control characters.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class InstanceIdRule
{
	/// <summary>The most UTF-16 code units a value may hold.</summary>
	public const int MAXIMUM_LENGTH = 255;

	/// <summary>The most UTF-16 code units an entity name may hold: what <c>@name@key</c> leaves with a key of one.</summary>
	public const int MAXIMUM_ENTITY_NAME_LENGTH = MAXIMUM_LENGTH - 3;

	/// <summary>Reports whether a character may appear in an instance id, an entity name or an entity key.</summary>
	/// <param name="rune">The character to test.</param>
	/// <returns><see langword="true"/> if <paramref name="rune"/> is a Unicode letter, combining mark or decimal digit, or one of <c>-</c>, <c>_</c>, <c>:</c> and <c>@</c>; otherwise <see langword="false"/>.</returns>
	/// <remarks>An unpaired surrogate reaches this as U+FFFD, which is refused.</remarks>
	public static bool IsAllowed(Rune rune)
		=> rune.Value == '-' || rune.Value == '_' || rune.Value == ':' || rune.Value == EntityInstanceId.SEPARATOR
			|| Rune.GetUnicodeCategory(rune) is UnicodeCategory.UppercaseLetter
				or UnicodeCategory.LowercaseLetter
				or UnicodeCategory.TitlecaseLetter
				or UnicodeCategory.ModifierLetter
				or UnicodeCategory.OtherLetter
				or UnicodeCategory.NonSpacingMark
				or UnicodeCategory.SpacingCombiningMark
				or UnicodeCategory.EnclosingMark
				or UnicodeCategory.DecimalDigitNumber;

	/// <summary>Checks a workflow instance id, which may be an entity id in the <c>@name@key</c> form.</summary>
	/// <param name="value">The id to check, which may be <see langword="null"/>.</param>
	/// <param name="field">The name of the field or parameter the id came from, which the reason names.</param>
	/// <param name="reason">When the id is refused, why; otherwise <see langword="null"/>. It never holds <paramref name="value"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="value"/> follows the rule; otherwise <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="field"/> is <see langword="null"/>.</exception>
	public static bool TryValidate(string? value, string field, [NotNullWhen(false)] out string? reason)
	{
		ArgumentNullException.ThrowIfNull(field);

		if (!HasAllowedShape(value, allowSeparator: true))
		{
			reason = $"{field} must be 1 to {MAXIMUM_LENGTH} characters, each a Unicode letter, combining mark or decimal digit, or one of '-', '_', ':' and '@'.";
			return false;
		}

		if (EntityInstanceId.TryParse(value, out string? name, out string? key) && (name.Length == 0 || key.Length == 0))
		{
			reason = $"{field} is an entity id of the form @name@key, which needs a non-empty name and a non-empty key.";
			return false;
		}

		reason = null;
		return true;
	}

	/// <summary>Checks an entity name.</summary>
	/// <param name="value">The name to check, which may be <see langword="null"/>.</param>
	/// <param name="field">The name of the field or parameter the name came from, which the reason names.</param>
	/// <param name="reason">When the name is refused, why; otherwise <see langword="null"/>. It never holds <paramref name="value"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="value"/> follows the rule, holds no <c>@</c> and is at most <see cref="MAXIMUM_ENTITY_NAME_LENGTH"/> long; otherwise <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="field"/> is <see langword="null"/>.</exception>
	public static bool TryValidateEntityName(string? value, string field, [NotNullWhen(false)] out string? reason)
	{
		ArgumentNullException.ThrowIfNull(field);

		if (value is { Length: > MAXIMUM_ENTITY_NAME_LENGTH } || !HasAllowedShape(value, allowSeparator: false))
		{
			reason = $"{field} must be 1 to {MAXIMUM_ENTITY_NAME_LENGTH} characters, each a Unicode letter, combining mark or decimal digit, or one of '-', '_' and ':'; it must not contain '@'.";
			return false;
		}

		reason = null;
		return true;
	}

	/// <summary>Checks an entity key.</summary>
	/// <param name="value">The key to check, which may be <see langword="null"/>.</param>
	/// <param name="field">The name of the field or parameter the key came from, which the reason names.</param>
	/// <param name="reason">When the key is refused, why; otherwise <see langword="null"/>. It never holds <paramref name="value"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="value"/> follows the rule, <c>@</c> included; otherwise <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="field"/> is <see langword="null"/>.</exception>
	public static bool TryValidateEntityKey(string? value, string field, [NotNullWhen(false)] out string? reason)
	{
		ArgumentNullException.ThrowIfNull(field);

		if (!HasAllowedShape(value, allowSeparator: true))
		{
			reason = $"{field} must be 1 to {MAXIMUM_LENGTH} characters, each a Unicode letter, combining mark or decimal digit, or one of '-', '_', ':' and '@'.";
			return false;
		}

		reason = null;
		return true;
	}

	/// <summary>Throws when an instance id breaks the rule.</summary>
	/// <param name="value">The id to check, which may be <see langword="null"/>.</param>
	/// <param name="paramName">The name of the parameter the id came from.</param>
	/// <exception cref="ArgumentException"><paramref name="value"/> is <see langword="null"/> or breaks the rule. The message never holds the value.</exception>
	public static void ThrowIfInvalid(string? value, string paramName)
	{
		if (!TryValidate(value, paramName, out string? reason))
		{
			throw new ArgumentException(reason, paramName);
		}
	}

	private static bool HasAllowedShape(string? value, bool allowSeparator)
	{
		if (string.IsNullOrEmpty(value) || value.Length > MAXIMUM_LENGTH)
		{
			return false;
		}

		foreach (Rune rune in value.EnumerateRunes())
		{
			if (!IsAllowed(rune) || (!allowSeparator && rune.Value == EntityInstanceId.SEPARATOR))
			{
				return false;
			}
		}

		return true;
	}
}
