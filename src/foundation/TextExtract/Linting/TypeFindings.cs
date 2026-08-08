// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Reading;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Finds the typed fields whose pattern cannot match any text that their type accepts.
/// </summary>
/// <remarks>
/// <para>
/// The check compares characters and does not parse values. Every text of a type is made of a few characters and starts with one
/// of a few of them, which depend on the format version. A field is reported when its expanded pattern cannot match a text that
/// is not empty, starts that way and holds no other character. A pattern that can may still never convert, so the check reports
/// less than all such fields and never a field that can convert. Letters are taken in either case, because a rule can ignore case.
/// </para>
/// <para>
/// A field is not judged when its pattern is not read in full, or when a rule that references it is not: such a rule may ignore
/// white space, which changes what the field pattern matches. A <c>default</c> does not change the judgement, because it fills
/// empty cells only and no captured text becomes typed by it. The finding is positioned at the line and column of the name of the
/// field.
/// </para>
/// </remarks>
internal static class TypeFindings
{
	private const string DIGITS = "0123456789";
	private const string HEX_DIGITS = DIGITS + "abcdef";
	private const string SIGNED_DIGITS = "+-" + DIGITS;

	/// <summary>
	/// Adds the findings of <c>TX0609</c>.
	/// </summary>
	/// <param name="template">The template.</param>
	/// <param name="findings">The list that receives the findings.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each typed field is examined.</param>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	internal static void Collect(TextExtractTemplate template, List<Diagnostic> findings, CancellationToken cancellationToken)
	{
		FieldDefinition[] fields = template.FieldTable;
		for (int f = 0; f < fields.Length; f++)
		{
			FieldDefinition field = fields[f];
			if (field.Type == FieldType.Text)
			{
				continue;
			}

			cancellationToken.ThrowIfCancellationRequested();
			PatternAlternation? root = PatternParser.TryParse(field.Pattern, out bool hasUnexaminedPart);
			if (root is null || hasUnexaminedPart || IsInARuleThatIsNotRead(template, f))
			{
				continue;
			}

			(string first, string others) = Characters(field.Type, template.FormatVersion);
			if (!Examine(root, SetOf(first), SetOf(first + others)).CanStartText)
			{
				findings.Add(DiagnosticFactory.TypeNeverConverts(field.NameLine, field.NameColumn, field.Name, FieldTypeWords.GetWord(field.Type)));
			}
		}
	}

	private static bool IsInARuleThatIsNotRead(TextExtractTemplate template, int fieldIndex) =>
		template.States.Any(state => state.Rules.Any(rule =>
			rule.References.Any(reference => reference.FieldIndex == fieldIndex) && PatternParser.TryParse(rule.WrappedPattern) is null));

	// The characters a text of the type may start with, and those it may hold besides them.
	private static (string First, string Others) Characters(FieldType type, int formatVersion) => type switch
	{
		FieldType.Int => (SIGNED_DIGITS, string.Empty),
		FieldType.UInt => (DIGITS, string.Empty),
		FieldType.Decimal => (SIGNED_DIGITS, "."),
		FieldType.Bool => ("tyoefnd", "trueyesonenabledfalsenooffdisabled"),
		FieldType.IPv4 => (DIGITS, "."),
		FieldType.Cidr4 => (DIGITS, "./"),
		FieldType.IPv6 => (HEX_DIGITS + ":", "."),
		FieldType.Cidr6 => (HEX_DIGITS + ":", "./"),
		FieldType.Mac => (HEX_DIGITS, ":-."),
		FieldType.Duration => (DIGITS, formatVersion >= 3 ? ":wdhms ,weekdayhourminutesecond" : ":wdhms"),

		// A byte count, the type that is left.
		_ => (DIGITS, formatVersion >= 3 ? " bkmgti." : " bkmgti"),
	};

	private static CharacterSet SetOf(string characters) =>
		characters.Aggregate(CharacterSet.Empty, static (set, character) => set.Union(CharacterSet.OfIgnoringCase(character)));

	private static Reach Examine(PatternAlternation alternation, CharacterSet first, CharacterSet all)
	{
		Reach result = default;
		foreach (PatternSequence alternative in alternation.Alternatives)
		{
			Reach reach = Examine(alternative, first, all);
			result = new Reach(result.CanMatch || reach.CanMatch, result.CanBeEmpty || reach.CanBeEmpty, result.CanStartText || reach.CanStartText);
		}

		return result;
	}

	private static Reach Examine(PatternSequence sequence, CharacterSet first, CharacterSet all)
	{
		bool empty = true;
		bool starts = false;
		foreach (PatternItem item in sequence.Items)
		{
			Reach reach = Examine(item, first, all);
			if (!reach.CanMatch)
			{
				return default;
			}

			// The text starts in this item only when everything before it can be empty.
			starts |= empty && reach.CanStartText;
			empty &= reach.CanBeEmpty;
		}

		return new Reach(true, empty, starts);
	}

	private static Reach Examine(PatternItem item, CharacterSet first, CharacterSet all)
	{
		if (item.IsZeroWidth)
		{
			return new Reach(true, true, false);
		}

		Reach once = item.Group is null
			? new Reach(item.Set.Intersects(all), false, item.Set.Intersects(first))
			: Examine(item.Group, first, all);
		return new Reach(once.CanMatch || item.Min == 0, once.CanBeEmpty || item.Min == 0, once.CanStartText);
	}

	// What a part of a pattern can do with the characters of the type alone: match at all, match nothing, and match a text that is not
	// empty and starts as a text of the type does.
	private readonly record struct Reach(bool CanMatch, bool CanBeEmpty, bool CanStartText);
}
