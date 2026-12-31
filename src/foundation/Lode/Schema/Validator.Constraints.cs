// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Syntax;

namespace GoldBull.Lode.Schema;

/// <content>The constraints, which change no value.</content>
internal sealed partial class Validator
{
	private void CheckConstraint(TypeTerm term, Item item)
	{
		LodeNode value = item.Value;
		// The parser sets the values that the kind of a term calls for, which is what each ! in this file relies on.
		switch (term.Kind)
		{
			case TermKind.Literal:
				Charge(item, _measures.Of(value).Units / 64);
				if (!value.Equals(term.Low))
				{
					Error(item, DiagnosticCodes.GBLD0508, MessageText.Range(term));
				}

				break;
			// A bound or range term has the values that its kind names, and a length term its size.
			case TermKind.Bound when term.Text == "!=":
				Charge(item, _measures.Of(value).Units / 64);
				if (value.Equals(term.Low))
				{
					Error(item, DiagnosticCodes.GBLD0520, MessageText.Of(value), MessageText.Of(term.Low!));
				}

				break;
			case TermKind.Range or TermKind.Bound:
				Charge(item, _measures.Of(value).Units / 64);
				if (Holds(term, value) is not { } holds)
				{
					Mismatch(item, term.Low!.Kind.ToString());
				}
				else if (!holds)
				{
					Error(item, DiagnosticCodes.GBLD0502, MessageText.Of(value), MessageText.Range(term));
				}

				break;
			case TermKind.Length:
				CheckLength(term.Size!, item);
				break;
			default:
				CheckPattern(term, item);
				break;
		}
	}

	// Null for a value that has no order with the bounds.
	private static bool? Holds(TypeTerm term, LodeNode value)
	{
		// A bound has its value, and a range both of its ends.
		if (Evaluator.Compare(value, term.Low!) is not { } low)
		{
			return null;
		}

		if (term.Kind == TermKind.Range)
		{
			return low >= 0 && Evaluator.Compare(value, term.High!) is <= 0;
		}

		return term.Text switch
		{
			">=" => low >= 0,
			">" => low > 0,
			"<=" => low <= 0,
			"<" => low < 0,
			"!=" => low != 0,
			_ => low == 0,
		};
	}

	private void CheckLength(TypeTerm size, Item item)
	{
		// Counting the characters of a string costs its length, so that is charged first.
		Charge(item, item.Value is LodeString counting ? counting.Value.Length / 64 : 0);
		long? length = item.Value switch
		{
			LodeString text => text.Value.EnumerateRunes().Count(),
			LodeBytes bytes => bytes.Value.Length,
			LodeList list => list.Items.Count,
			LodeMap map => map.Entries.Count,
			_ => null,
		};
		if (length is not { } counted)
		{
			Mismatch(item, "a value with a length");
			return;
		}

		LodeInteger number = new(counted);
		bool holds = size.Kind == TermKind.Literal ? number.Equals(size.Low) : Holds(size, number) == true;
		if (!holds)
		{
			Error(item, DiagnosticCodes.GBLD0504, counted.ToString(CultureInfo.InvariantCulture), MessageText.Range(size));
		}
	}

	// Matching is charged by the bytes of the input times the size of the pattern, before it is done.
	private void CheckPattern(TypeTerm term, Item item)
	{
		if (item.Value is not LodeString text)
		{
			Mismatch(item, "String");
			return;
		}

		(Regex pattern, long size) = _model.Patterns[term];
		long blocks = (Encoding.UTF8.GetByteCount(text.Value) + 63L) / 64;
		Charge(item, blocks * ((size + 63) / 64));
		if (!pattern.IsMatch(text.Value))
		{
			Error(item, DiagnosticCodes.GBLD0503, MessageText.Of(text), DiagnosticFactory.Clean(term.Text, 80));
		}
	}
}
