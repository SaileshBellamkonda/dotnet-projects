// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Syntax;

namespace GoldBull.Lode.Schema;

/// <content>The document that a rule sees as <c>$</c> while an alternative is tried.</content>
/// <remarks>
/// <para>
/// The validated document does not exist yet then, so its defaults are filled in ahead, along every type that the value
/// leaves no choice about. A union that two alternatives could take stays as written.
/// </para>
/// </remarks>
internal sealed partial class Validator
{
	// Gives _value: the value with the defaults of the type. The depths are those of the check of the same value.
	private IEnumerable<object> Fill(TypeSyntax type, LodeNode value, int depth)
	{
		IReadOnlyList<TypeTerm>? terms = type.Alternatives.Count == 1 ? type.Alternatives[0] : OnlyChoice(type, value);
		LodeNode current = value;
		foreach (TypeTerm term in terms ?? [])
		{
			Enter(_input, depth);
			Charge(_input, 1);
			_value = current;
			// The parser gives every list and map term its item type, which is what the ! below relies on.
			switch (term.Kind)
			{
				case TermKind.Named when _model.Named.TryGetValue(term, out Declaration? named):
					yield return Fill(named.Node.Type, current, depth + 2);
					break;
				case TermKind.List when current is LodeList list:
					// A list term always has its item type.
					yield return FillList(term.Item!, list, depth);
					break;
				case TermKind.Map when current is LodeMap map:
					yield return FillMap(term, map, depth);
					break;
				case TermKind.Record when current is LodeMap record:
					yield return FillRecord(term, record, depth);
					break;
				case TermKind.Tag when current is LodeTagged { Payload: { } payload } tagged && term.Item is not null && tagged.Name == term.Text:
					yield return Fill(term.Item, payload, depth + 1);
					_value = ReferenceEquals(_value, payload) ? tagged : new LodeTagged(tagged.Name, _value);
					break;
				default:
					break;
			}

			current = _value;
		}

		_value = current;
	}

	// The alternative of the tag, or the only one that could take a value of this kind.
	private IReadOnlyList<TypeTerm>? OnlyChoice(TypeSyntax type, LodeNode value)
	{
		if (value is not (LodeMap or LodeList or LodeTagged))
		{
			return null;
		}

		Charge(_input, type.Alternatives.Count);
		if (value is LodeTagged tagged)
		{
			return type.Alternatives.FirstOrDefault(alternative => HasTag(alternative, tagged.Name));
		}

		IReadOnlyList<TypeTerm>? only = null;
		foreach (IReadOnlyList<TypeTerm> alternative in type.Alternatives)
		{
			if (alternative.All(term => CanTake(term, value)))
			{
				if (only is not null)
				{
					return null;
				}

				only = alternative;
			}
		}

		return only;
	}

	private bool CanTake(TypeTerm term, LodeNode value)
		=> term.Kind switch
		{
			TermKind.Record or TermKind.Map => value is LodeMap,
			TermKind.List => value is LodeList,
			TermKind.Length => true,
			TermKind.Bound => term.Text == "!=",
			TermKind.Named => _model.Named.TryGetValue(term, out Declaration? named)
				? (value is LodeMap ? named.TakesMaps : named.TakesLists)
				: term.Text == "any",
			_ => false,
		};

	private IEnumerable<object> FillList(TypeSyntax type, LodeList list, int depth)
	{
		LodeNode[]? changed = null;
		for (int index = 0; index < list.Items.Count; index++)
		{
			LodeNode element = list.Items[index];
			Charge(_input, 1);
			yield return Fill(type, element, depth + 1);
			if (!ReferenceEquals(_value, element))
			{
				changed ??= [.. list.Items];
				changed[index] = _value;
			}
		}

		_value = changed is null ? list : new LodeList(changed);
	}

	private IEnumerable<object> FillMap(TypeTerm term, LodeMap map, int depth)
	{
		KeyValuePair<string, LodeNode>[]? changed = null;
		for (int index = 0; index < map.Entries.Count; index++)
		{
			(string key, LodeNode value) = map.Entries[index];
			Charge(_input, 1);
			// A map term always has its value type.
			yield return Fill(term.Item!, value, depth + 1);
			if (!ReferenceEquals(_value, value))
			{
				changed ??= [.. map.Entries];
				changed[index] = new(key, _value);
			}
		}

		_value = changed is null ? map : new LodeMap(changed);
	}

	private IEnumerable<object> FillRecord(TypeTerm term, LodeMap map, int depth)
	{
		Dictionary<string, FieldSyntax> fields = _model.Records[term];
		KeyValuePair<string, LodeNode>[]? changed = null;
		for (int index = 0; index < map.Entries.Count; index++)
		{
			(string key, LodeNode value) = map.Entries[index];
			Charge(_input, 1);
			if (fields.TryGetValue(key, out FieldSyntax? field))
			{
				yield return Fill(field.Type, value, depth + 1);
				if (!ReferenceEquals(_value, value))
				{
					changed ??= [.. map.Entries];
					changed[index] = new(key, _value);
				}
			}
		}

		List<KeyValuePair<string, LodeNode>>? filled = null;
		foreach (FieldSyntax field in term.Fields)
		{
			Charge(_input, 1);
			if (!map.TryGetValue(field.Name, out _) && _model.Defaults.TryGetValue(field, out LodeNode? value))
			{
				filled ??= [];
				filled.Add(new(field.Name, value));
			}
		}

		_value = changed is null && filled is null ? map : new LodeMap([.. changed ?? [.. map.Entries], .. filled ?? []]);
	}
}
