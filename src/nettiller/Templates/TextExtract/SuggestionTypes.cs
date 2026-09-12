// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Gives each field of a plan the type that every value of the sample supports, with the engine as the judge.
/// </summary>
/// <remarks>
/// <para>
/// The types are tried in a fixed order, from the one that accepts the fewest texts to the one that accepts the most among those that share texts: Boolean words, integers, unsigned integers (for a number too
/// large for a signed one), byte counts (for a number with a unit), IPv4 and IPv6 addresses, MAC addresses and durations. For each type a template of format version 2 with one field of that type is read by the engine
/// and given the distinct values of the column, one to a line, with strict typing: the extraction succeeds exactly when every value is valid for the type, so the rules of the types are the engine's and not copies of them.
/// A field without a value, or one that collects, stays text, and so does a field that fits no type.
/// </para>
/// <para>
/// A number that is written with leading zeros (<c>00123</c>) or a plus sign is an identifier or a format, not a quantity, and the typed form of the document would write it as <c>123</c> and <c>5</c>: a column with such a value is
/// not tried as an integer, an unsigned integer or a byte count, and stays text unless another type fits it.
/// </para>
/// </remarks>
internal static class SuggestionTypes
{
	private static readonly (FieldType Type, string Word)[] _candidates =
	[
		(FieldType.Bool, "bool"),
		(FieldType.Int, "int"),
		(FieldType.UInt, "uint"),
		(FieldType.Bytes, "bytes"),
		(FieldType.IPv4, "ipv4"),
		(FieldType.IPv6, "ipv6"),
		(FieldType.Mac, "mac"),
		(FieldType.Duration, "duration"),
	];

	private static readonly FrozenDictionary<FieldType, string> _words = _candidates.ToFrozenDictionary(static candidate => candidate.Type, static candidate => candidate.Word);

	/// <summary>Gets the word that names a type in a template.</summary>
	/// <param name="type">A type other than <see cref="FieldType.Text"/>.</param>
	/// <returns>The word after <c>as</c>.</returns>
	internal static string WordOf(FieldType type) => _words[type];

	/// <summary>Sets the type of each field of a plan.</summary>
	/// <param name="plan">The plan.</param>
	internal static void Assign(SuggestionPlan plan)
	{
		ArgumentNullException.ThrowIfNull(plan);

		(FieldType Type, TextExtractTemplate Probe)[] probes = [.. _candidates.Select(static candidate => (candidate.Type, TextExtractTemplate.ParseOrThrow(ProbeSource(candidate.Word))))];
		ExtractOptions strict = new() { StrictTypes = true };
		foreach (SuggestionPlan.Field field in plan.Fields)
		{
			if (field.IsCollect || field.Values.Count == 0)
			{
				continue;
			}

			string text = string.Join('\n', field.Values.Distinct(StringComparer.Ordinal));
			bool padded = field.Values.Exists(IsPadded);
			foreach ((FieldType type, TextExtractTemplate probe) in probes)
			{
				if (padded && type is FieldType.Int or FieldType.UInt or FieldType.Bytes)
				{
					continue;
				}

				if (probe.Extract(text, strict).Succeeded)
				{
					field.Type = type;
					break;
				}
			}
		}
	}

	private static bool IsPadded(string value)
	{
		string text = value.Trim();
		string digits = text.StartsWith('-') ? text[1..] : text;
		return text.StartsWith('+') || (digits.Length > 1 && digits[0] == '0' && char.IsAsciiDigit(digits[1]));
	}

	private static string ProbeSource(string word) =>
		"textextract 2\nfield V `.+` as " + word + "\nstate Start\n  match `{{V}}$` then emit\n";
}
