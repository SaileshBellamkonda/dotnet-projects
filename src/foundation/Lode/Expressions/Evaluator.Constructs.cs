// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <content>Comprehensions, interpolated strings and computed standard tags.</content>
internal sealed partial class Evaluator
{
	private IEnumerable<object> EvaluateComprehension(ComprehensionNode loop, Scope scope, int level)
	{
		Enter(scope, loop, 1);
		yield return Evaluate(loop.Source, scope, level);
		if (_result is not LodeList source)
		{
			throw Error(scope, DiagnosticCodes.GBLD0403, loop.At, "for", _result.Kind.ToString());
		}

		// The elements are read once, which also bounds the loop.
		Charge(scope, _measures.Of(source).Units);
		List<LodeNode> items = [];
		foreach (LodeNode element in source.Items)
		{
			_cancellationToken.ThrowIfCancellationRequested();
			Scope inner = new(scope, scope.Document) { Variable = loop.Variable, Element = new Cell(element, scope) };
			if (loop.Filter is { } filter)
			{
				yield return Evaluate(filter, inner, level);
				if (!Boolean(scope, _result, "if", loop.At))
				{
					continue;
				}
			}

			yield return Evaluate(loop.Body, inner, level + 1);
			Copy(scope, _result, level + 1, loop.At);
			items.Add(_result);
		}

		Charge(scope, items.Count);
		_result = new LodeList(items);
		Leave(loop, 1);
	}

	private IEnumerable<object> EvaluateTemplate(TemplateNode template, Scope scope, int level)
	{
		Enter(scope, template, 1);
		string[] parts = new string[template.Parts.Count];
		long read = 0;
		for (int index = 0; index < parts.Length; index++)
		{
			yield return Evaluate(template.Parts[index], scope, level);
			parts[index] = TextOf(_result) ?? throw Error(scope, DiagnosticCodes.GBLD0403, template.At, "${ }", _result.Kind.ToString());
			read += parts[index].Length;
		}

		Charge(scope, read);
		Count(scope, 1, template.At);
		_result = Join(scope, template.At, parts, string.Empty);
		Leave(template, 1);
	}

	private IEnumerable<object> EvaluateStandardTag(LodeStandardTag tag, Scope scope, int level)
	{
		yield return Evaluate(tag.Argument, scope, level + 1);
		if (_result is not LodeString argument)
		{
			throw Error(scope, DiagnosticCodes.GBLD0303, tag.At, tag.Name);
		}

		if (tag.Name is "decimal" or "duration" && argument.Value.Length > Limits.MaxNumberChars)
		{
			throw TooLong(scope, tag.At);
		}

		Charge(scope, argument.Value.Length);
		Count(scope, 1, tag.At);
		_result = StandardTags.TryCreate(tag.Name, argument.Value, out LodeNode? value)
			? value
			: throw Error(scope, DiagnosticCodes.GBLD0304, tag.At, tag.Name);
	}
}
