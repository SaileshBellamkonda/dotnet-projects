// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Schema;

/// <content>The <c>where</c> rules.</content>
internal sealed partial class Validator
{
	// A clause sees the fields of a map by name, any other value as value, and the validated document as $.
	private async ValueTask RunRulesAsync(Declaration declaration, Item item, int depth)
	{
		Scope outer = new(null, declaration.Document);
		outer.Root = new Cell(_root, outer);
		LodeMap names = NamesOf(declaration, item.Value);
		Charge(item, 1 + (names.Entries.Count / 64));
		Scope scope = new MapState(names, outer).Scope;
		foreach ((LodeNode rule, string text, TextPosition at) in declaration.Node.Clauses)
		{
			LodeNode result;
			try
			{
				result = await _evaluator.EvaluateInAsync(rule, scope, depth).ConfigureAwait(false);
			}
			catch (EvaluationException fault) when (!EndsValidation(fault.Diagnostic.Code))
			{
				_failures++;
				if (_probing == 0)
				{
					_diagnostics.Add(fault.Diagnostic);
				}

				continue;
			}

			if (result is not LodeBoolean boolean)
			{
				_failures++;
				if (_probing == 0)
				{
					_diagnostics.Add(declaration.Document.Report(DiagnosticCodes.GBLD0403, at, "where", result.Kind.ToString()));
				}
			}
			else if (!boolean.Value)
			{
				Error(item, DiagnosticCodes.GBLD0507, DiagnosticFactory.Clean(text, 120));
			}
		}
	}

	private static bool EndsValidation(string code)
		=> code is DiagnosticCodes.GBLD0012 or DiagnosticCodes.GBLD0021 or DiagnosticCodes.GBLD0023 or DiagnosticCodes.GBLD0028;

	// An optional field that is absent reads as null by its name.
	private static LodeMap NamesOf(Declaration declaration, LodeNode value)
	{
		if (value is not LodeMap map)
		{
			return new LodeMap([new("value", value)]);
		}

		List<KeyValuePair<string, LodeNode>>? absent = null;
		HashSet<string> added = new(StringComparer.Ordinal);
		foreach (TypeTerm term in declaration.Node.Type.Alternatives.SelectMany(static alternative => alternative))
		{
			foreach (FieldSyntax field in term.Fields)
			{
				if (field.Optional && !map.TryGetValue(field.Name, out _) && added.Add(field.Name))
				{
					absent ??= [.. map.Entries];
					absent.Add(new(field.Name, new LodeNull()));
				}
			}
		}

		return absent is null ? map : new LodeMap(absent);
	}
}
