// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Builds <c>WHERE</c> clauses whose values cannot change their meaning.
/// </summary>
public static class RfcQuery
{
	/// <summary>
	/// Writes each value of an interpolated string as an ABAP literal.
	/// </summary>
	/// <param name="condition">The clause, as an interpolated string such as <c>$"MATNR = {number} AND MTART IN {types}"</c>.</param>
	/// <returns>The clause, for <see cref="RfcDestinationExtensions.GetTable{T}"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="condition"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when a placeholder is inside quotes; when a value is <see langword="null"/>, has a control character, is an empty collection or has a type without a literal.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Write no quotes around a placeholder. A <see cref="DateOnly"/> or <see cref="DateTime"/> is written as a date, a <see cref="TimeOnly"/> or <see cref="TimeSpan"/> as a time,
	/// a <see cref="bool"/> as <c>X</c> or blank, and a collection as the list of <c>IN</c>. Format specifiers have no effect. In a value used with <c>LIKE</c>, <c>%</c> and
	/// <c>_</c> stay wildcards. Only values are protected: never build the text around them from input.
	/// </para>
	/// </remarks>
	public static string Where(FormattableString condition)
	{
		ArgumentNullException.ThrowIfNull(condition);
		ThrowIfPlaceholderIsQuoted(condition.Format);

		object[] literals = [.. condition.GetArguments().Select(static value => ToLiteral(value))];
		return string.Format(CultureInfo.InvariantCulture, condition.Format, literals);
	}

	/// <summary>Writes a value, or each item of a collection, as a literal.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The literal, or the parenthesized list.</returns>
	private static string ToLiteral(object? value)
	{
		if (value is not IEnumerable items || value is string)
		{
			return ToScalarLiteral(value);
		}

		List<string> literals = [.. items.Cast<object?>().Select(static item => ToScalarLiteral(item))];
		return literals.Count > 0
			? $"( {string.Join(", ", literals)} )"
			: throw new ArgumentException("A list of values is empty, and IN has no empty list.", nameof(value));
	}

	/// <summary>Writes one value as a quoted literal.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The literal.</returns>
	private static string ToScalarLiteral(object? value)
	{
		string text = value switch
		{
			string s => s,
			char c => c.ToString(),
			bool flag => flag ? "X" : " ",
			DateOnly date => date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
			DateTime moment => moment.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
			TimeOnly time => time.ToString("HHmmss", CultureInfo.InvariantCulture),
			TimeSpan time => TimeOnly.FromTimeSpan(time).ToString("HHmmss", CultureInfo.InvariantCulture),
			sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal => ((IFormattable)value).ToString(format: null, CultureInfo.InvariantCulture),
			Enum or Guid => value.ToString()!,
			null => throw new ArgumentException("A value is null, which has no literal. Write IS NULL in the clause.", nameof(value)),
			_ => throw new ArgumentException($"A value of type {value.GetType().Name} has no literal.", nameof(value)),
		};

		// The value is not quoted in the message: it may hold data.
		return text.Any(char.IsControl)
			? throw new ArgumentException("A value has a control character, which a literal cannot hold.", nameof(value))
			: $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";
	}

	/// <summary>Throws when the format has a placeholder inside quotes, where the quotes of a literal would not protect the clause.</summary>
	/// <param name="format">The composite format string.</param>
	/// <exception cref="ArgumentException">A placeholder is inside quotes.</exception>
	private static void ThrowIfPlaceholderIsQuoted(string format)
	{
		char quote = '\0';
		for (int i = 0; i < format.Length; i++)
		{
			char current = format[i];
			if (quote == '\0' && current is '\'' or '`')
			{
				quote = current;
			}
			else if (current == quote)
			{
				quote = '\0';
			}
			else if (current == '{')
			{
				// A doubled brace is a literal one.
				if (i + 1 < format.Length && format[i + 1] == '{')
				{
					i++;
				}
				else if (quote != '\0')
				{
					throw new ArgumentException("A placeholder is inside quotes. Write none: the value gets its own.", nameof(format));
				}
			}
		}
	}
}
