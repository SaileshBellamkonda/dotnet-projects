// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;

namespace GoldBull.Lode.Schema;

/// <content>The terms that look into a value, and the defaults.</content>
internal sealed partial class Validator
{
	private readonly HashSet<FieldSyntax> _completing = new(ReferenceEqualityComparer.Instance);
	private readonly HashSet<FieldSyntax> _refused = new(ReferenceEqualityComparer.Instance);

	private IEnumerable<object> CheckShape(TypeTerm term, Item item, int depth)
	{
		switch (term.Kind)
		{
			case TermKind.Named:
				if (_model.Named.TryGetValue(term, out Declaration? named))
				{
					yield return CheckDeclaration(named, item, depth + 1);
				}
				else if (!BuiltInTypes.Matches(term.Text, item.Value))
				{
					Mismatch(item, term.Text);
				}

				break;
			case TermKind.List:
				if (item.Value is LodeList list)
				{
					yield return CheckList(term, list, item, depth);
				}
				else
				{
					Mismatch(item, "List");
				}

				break;
			case TermKind.Map:
				if (item.Value is LodeMap map)
				{
					yield return CheckMap(term, map, item, depth);
				}
				else
				{
					Mismatch(item, "Map");
				}

				break;
			case TermKind.Record:
				if (item.Value is LodeMap record)
				{
					yield return CheckRecord(term, record, item, depth);
				}
				else
				{
					Mismatch(item, "Map");
				}

				break;
			default:
				yield return CheckTag(term, item, depth);
				break;
		}
	}

	private IEnumerable<object> CheckTag(TypeTerm term, Item item, int depth)
	{
		if (item.Value is not LodeTagged tagged)
		{
			Mismatch(item, "@" + term.Text);
		}
		else if (tagged.Name != term.Text)
		{
			Error(item, DiagnosticCodes.GBLD0509, DiagnosticFactory.Clean(tagged.Name, 80), "@" + term.Text);
		}
		else if ((term.Item is null) != (tagged.Payload is null))
		{
			Mismatch(item, term.Item is null ? "@" + term.Text + " without a payload" : "@" + term.Text + " with a payload");
		}
		else if (term.Item is not null)
		{
			// Just checked: the value has a payload when the term has an item type.
			LodeNode payload = tagged.Payload!;
			yield return CheckType(term.Item, new Item(payload, PositionOf(payload, item.At), item.Path, item.Level + 1), depth + 1);
			_value = ReferenceEquals(_value, payload) ? tagged : new LodeTagged(tagged.Name, _value);
			yield break;
		}

		_value = item.Value;
	}

	private IEnumerable<object> CheckList(TypeTerm term, LodeList list, Item item, int depth)
	{
		long before = _failures;
		LodeNode[]? changed = null;
		for (int index = 0; index < list.Items.Count && !Failed(before); index++)
		{
			LodeNode element = list.Items[index];
			Item child = new(element, PositionOf(element, item.At), new ValuePath(item.Path, null, index), item.Level + 1);
			Charge(child, 1);
			// A list term always has its element type.
			yield return CheckType(term.Item!, child, depth + 1);
			if (!ReferenceEquals(_value, element))
			{
				changed ??= [.. list.Items];
				changed[index] = _value;
			}
		}

		_value = changed is null ? list : new LodeList(changed);
	}

	private TextPosition[]? KeyPositions(LodeMap map)
		=> _positions is not null && _positions.Keys.TryGetValue(map, out TextPosition[]? keys) ? keys : null;

	private IEnumerable<object> CheckMap(TypeTerm term, LodeMap map, Item item, int depth)
	{
		long before = _failures;
		TextPosition[]? keys = KeyPositions(map);
		KeyValuePair<string, LodeNode>[]? changed = null;
		for (int index = 0; index < map.Entries.Count && !Failed(before); index++)
		{
			(string key, LodeNode value) = map.Entries[index];
			ValuePath path = new(item.Path, key);
			TextPosition at = keys is null ? item.At : keys[index];
			Charge(item with { At = at }, 1);
			// A map term always has its key and value type.
			yield return CheckType(term.Key!, new Item(new LodeString(key), at, path, item.Level + 1), depth + 1);
			yield return CheckType(term.Item!, new Item(value, PositionOf(value, at), path, item.Level + 1), depth + 1);
			if (!ReferenceEquals(_value, value))
			{
				changed ??= [.. map.Entries];
				changed[index] = new(key, _value);
			}
		}

		_value = changed is null ? map : new LodeMap(changed);
	}

	// Unknown and missing keys come first, so that an alternative that cannot match is left at once.
	private IEnumerable<object> CheckRecord(TypeTerm term, LodeMap map, Item item, int depth)
	{
		long before = _failures;
		Dictionary<string, FieldSyntax> fields = _model.Records[term];
		TextPosition[]? keys = KeyPositions(map);
		Charge(item, (map.Entries.Count + term.Fields.Count) / 16);
		for (int index = 0; index < map.Entries.Count; index++)
		{
			string key = map.Entries[index].Key;
			if (!fields.ContainsKey(key))
			{
				Error(keys is null ? item.At : keys[index], new ValuePath(item.Path, key), DiagnosticCodes.GBLD0506, DiagnosticFactory.Clean(key, 80));
			}
		}

		foreach (FieldSyntax field in term.Fields)
		{
			if (field is { Optional: false, Default: null } && !map.TryGetValue(field.Name, out _))
			{
				Error(item, DiagnosticCodes.GBLD0505, DiagnosticFactory.Clean(field.Name, 80));
			}
		}

		KeyValuePair<string, LodeNode>[]? changed = null;
		for (int index = 0; index < map.Entries.Count && !Failed(before); index++)
		{
			(string key, LodeNode value) = map.Entries[index];
			if (fields.TryGetValue(key, out FieldSyntax? field))
			{
				TextPosition at = keys is null ? item.At : keys[index];
				Item child = new(value, PositionOf(value, at), new ValuePath(item.Path, key), item.Level + 1);
				Charge(child, 1);
				yield return CheckType(field.Type, child, depth + 1);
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
			if (Failed(before) || field.Default is null || map.TryGetValue(field.Name, out _))
			{
				continue;
			}

			if (!_model.Defaults.TryGetValue(field, out LodeNode? value))
			{
				yield return Complete(field, depth + 1);
				if (!_model.Defaults.TryGetValue(field, out value))
				{
					continue;
				}
			}

			Count(item, value, item.Level + 1);
			filled ??= [];
			filled.Add(new(field.Name, value));
		}

		_value = changed is null && filled is null ? map : new LodeMap([.. changed ?? [.. map.Entries], .. filled ?? []]);
	}

	private void Count(Item item, LodeNode value, int level)
	{
		Measure measure = _measures.Of(value);
		if (level + measure.Levels - 1 > Limits.MaxDepth)
		{
			throw Abort(DiagnosticCodes.GBLD0011, item.At, Limits.MaxDepth);
		}

		if (!_budget.TryCountNodes(measure.Values))
		{
			throw Abort(DiagnosticCodes.GBLD0012, item.At, Limits.MaxNodes);
		}
	}

	// A default is evaluated once, completed with the defaults of its type and checked against it, when the schema loads.
	private IEnumerable<object> Complete(FieldSyntax field, int depth)
	{
		if (!_loading || _model.Defaults.ContainsKey(field) || _refused.Contains(field))
		{
			yield break;
		}

		Declaration declaration = _model.Fields[field];
		SourceDocument outer = _document;
		int probing = _probing;
		long failures = _failures;
		_document = declaration.Document;

		// A fault of a default is one of the schema, also while an alternative around it is tried.
		_probing = 0;
		if (!_completing.Add(field))
		{
			Error(field.DefaultAt, null, DiagnosticCodes.GBLD0519, DiagnosticFactory.Clean(field.Name, 80));
			_document = outer;
			_probing = probing;
			_failures = failures;
			yield break;
		}

		// Only fields with a default are completed.
		yield return EvaluateDefaultAsync(field.Default!, declaration.Values, depth, _cancellationToken);
		LodeNode written = _value;
		long before = _failures;
		yield return CheckType(field.Type, new Item(written, field.DefaultAt, null, 1), depth);
		if (_failures == before)
		{
			_model.Defaults[field] = _value;
		}
		else
		{
			_refused.Add(field);
		}

		_completing.Remove(field);
		_document = outer;
		_probing = probing;
		_failures = failures;
	}

	// Leaves the value where a check leaves its own, so that the iterator takes it after the driver has awaited the task.
	private async Task EvaluateDefaultAsync(LodeNode written, Scope scope, int depth, CancellationToken cancellationToken)
		=> _value = await _evaluator.EvaluateInAsync(written, scope, depth, cancellationToken).ConfigureAwait(false);
}
