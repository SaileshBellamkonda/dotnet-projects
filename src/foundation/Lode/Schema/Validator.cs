// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Checks one value against a type, fills its defaults and reports every violation.
/// </summary>
/// <remarks>
/// <para>
/// Each check is an iterator that yields the checks it needs, and one loop runs them, so neither the value nor the types
/// can exhaust the stack. While an alternative of a union is tried, nothing is reported or kept.
/// </para>
/// </remarks>
internal sealed partial class Validator
{
	private readonly TypeModel _model;
	private readonly EvaluationLimits _budget;
	private readonly Evaluator _evaluator;
	private readonly DiagnosticBag _diagnostics;
	private readonly Measures _measures = new();
	private readonly SourcePositions? _positions;
	private readonly bool _loading;
	private readonly CancellationToken _cancellationToken;
	private readonly List<(Declaration Declaration, Item Item, SourceDocument Document, int Depth)> _rules = [];
	private SourceDocument _document;
	private LodeNode _value = new LodeNull();
	private LodeNode _root = new LodeNull();
	private TypeSyntax? _declared;
	private Item _input;
	private LodeNode? _mismatched;
	private long _failures;
	private int _probing;

	/// <summary>Initializes a validator of one operation.</summary>
	/// <param name="model">The types.</param>
	/// <param name="budget">What the operation may spend.</param>
	/// <param name="evaluator">What runs the rules and the defaults, with the same budget.</param>
	/// <param name="diagnostics">Receives the violations.</param>
	/// <param name="document">The document that the diagnostics point into.</param>
	/// <param name="positions">Where its values stand, or <see langword="null"/>.</param>
	/// <param name="loading">Whether defaults are still to be completed.</param>
	/// <param name="cancellationToken">The token of the operation.</param>
	public Validator(
		TypeModel model,
		EvaluationLimits budget,
		Evaluator evaluator,
		DiagnosticBag diagnostics,
		SourceDocument document,
		SourcePositions? positions,
		bool loading,
		CancellationToken cancellationToken)
	{
		_model = model;
		_budget = budget;
		_evaluator = evaluator;
		_diagnostics = diagnostics;
		_document = document;
		_positions = positions;
		_loading = loading;
		_cancellationToken = cancellationToken;
	}

	private LodeLimits Limits => _budget.Limits;

	/// <summary>Validates a value against a declared type and then runs the rules.</summary>
	/// <param name="declaration">The type.</param>
	/// <param name="item">The value.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the value with its defaults.</returns>
	/// <exception cref="EvaluationException">Thrown when a limit ends the validation.</exception>
	public async ValueTask<LodeNode> RunAsync(Declaration declaration, Item item)
	{
		_root = item.Value;
		_declared = declaration.Node.Type;
		_input = item;
		await DriveAsync(CheckDeclaration(declaration, item, 1)).ConfigureAwait(false);
		LodeNode result = _value;
		_root = result;
		await RunQueuedAsync().ConfigureAwait(false);
		return result;
	}

	/// <summary>Completes the default of a field, unless that is done.</summary>
	/// <param name="field">The field.</param>
	/// <returns>A <see cref="ValueTask"/> that completes with the default in the model.</returns>
	/// <exception cref="EvaluationException">Thrown when the default cannot be evaluated or a limit ends the work.</exception>
	public async ValueTask CompleteAsync(FieldSyntax field)
	{
		await DriveAsync(Complete(field, 1)).ConfigureAwait(false);
		_root = _value;
		await RunQueuedAsync().ConfigureAwait(false);
	}

	private async ValueTask RunQueuedAsync()
	{
		foreach ((Declaration declaration, Item item, SourceDocument document, int depth) in _rules)
		{
			_document = document;
			await RunRulesAsync(declaration, item, depth).ConfigureAwait(false);
		}

		_rules.Clear();
	}

	private static async ValueTask DriveAsync(IEnumerable<object> first)
	{
		Stack<IEnumerator<object>> steps = new();
		steps.Push(first.GetEnumerator());
		try
		{
			while (steps.TryPeek(out IEnumerator<object>? step))
			{
				if (!step.MoveNext())
				{
					steps.Pop().Dispose();
				}
				else if (step.Current is Task work)
				{
					await work.ConfigureAwait(false);
				}
				else
				{
					steps.Push(((IEnumerable<object>)step.Current).GetEnumerator());
				}
			}
		}
		finally
		{
			while (steps.TryPop(out IEnumerator<object>? step))
			{
				step.Dispose();
			}
		}
	}

	private void Charge(Item item, long steps)
	{
		_cancellationToken.ThrowIfCancellationRequested();
		if (!_budget.TryCountSteps(steps))
		{
			throw Abort(DiagnosticCodes.GBLD0023, item.At, _budget.MaxSteps);
		}
	}

	private EvaluationException Abort(string code, TextPosition at, long limit)
		=> new(_document.Report(code, at, DiagnosticFactory.Text(limit)));

	private void Error(Item item, string code, params ReadOnlySpan<string> values)
		=> Error(item.At, item.Path, code, values);

	private void Error(TextPosition at, ValuePath? path, string code, params ReadOnlySpan<string> values)
	{
		_failures++;
		if (_probing > 0)
		{
			return;
		}

		// A path costs its length, so none is written once nothing more is kept.
		if (_diagnostics is { HasRoom: false, HasErrors: true })
		{
			_diagnostics.Drop();
		}
		else
		{
			LodeDiagnostic diagnostic = _document.Report(code, at, values);
			_diagnostics.Add(path is null ? diagnostic : diagnostic with { Path = path.ToString() });
		}
	}

	// One wrong kind is one violation, however many terms of the type notice it.
	private void Mismatch(Item item, string expected)
	{
		if (_probing > 0)
		{
			_failures++;
		}
		else if (!ReferenceEquals(_mismatched, item.Value))
		{
			_mismatched = item.Value;
			Error(item, DiagnosticCodes.GBLD0501, expected, item.Value.Kind.ToString());
		}
	}

	private bool Failed(long before)
		=> _probing > 0 && _failures > before;

	private TextPosition PositionOf(LodeNode value, TextPosition otherwise)
		=> _positions is not null && _positions.Values.TryGetValue(value, out TextPosition at) ? at : otherwise;

	// Each term and each type name that is followed is a level of evaluation.
	private void Enter(Item item, int depth)
	{
		if (depth > Limits.MaxEvaluationDepth)
		{
			throw Abort(DiagnosticCodes.GBLD0028, item.At, Limits.MaxEvaluationDepth);
		}
	}

	private IEnumerable<object> CheckDeclaration(Declaration declaration, Item item, int depth)
	{
		Enter(item, depth);
		long before = _failures;
		yield return CheckType(declaration.Node.Type, item, depth + 1);
		if (declaration.Node.Clauses.Count == 0 || _failures > before)
		{
			yield break;
		}

		if (_probing > 0)
		{
			LodeNode value = _value;
			if (_declared is not null)
			{
				yield return Fill(_declared, _input.Value, 2);
				_root = _value;
				_declared = null;
			}

			LodeNode around = _root;
			_root = item.Path is null ? value : around;
			yield return RunRulesAsync(declaration, item with { Value = value }, depth).AsTask();
			_root = around;
			_value = value;
		}
		else
		{
			_rules.Add((declaration, item with { Value = _value }, _document, depth));
		}
	}

	private IEnumerable<object> CheckType(TypeSyntax type, Item item, int depth)
	{
		if (type.Alternatives.Count == 1)
		{
			yield return CheckTerms(type.Alternatives[0], item, depth);
			yield break;
		}

		if (item.Value is LodeTagged tagged)
		{
			Charge(item, type.Alternatives.Count);
			IReadOnlyList<TypeTerm>? chosen = type.Alternatives.FirstOrDefault(alternative => HasTag(alternative, tagged.Name));
			if (chosen is not null)
			{
				yield return CheckTerms(chosen, item, depth);
				yield break;
			}

			string[] tags = [.. type.Alternatives.SelectMany(Tags).Take(8).Select(static tag => "@" + tag)];
			if (tags.Length > 0)
			{
				Error(item, DiagnosticCodes.GBLD0509, DiagnosticFactory.Clean(tagged.Name, 80), DiagnosticFactory.Clean(string.Join(", ", tags), 200));
				_value = item.Value;
				yield break;
			}
		}

		foreach (IReadOnlyList<TypeTerm> alternative in type.Alternatives)
		{
			Charge(item, 1);
			long before = _failures;
			_probing++;
			yield return CheckTerms(alternative, item, depth);
			_probing--;
			bool matches = _failures == before;
			_failures = before;
			if (matches)
			{
				yield break;
			}
		}

		string names = string.Join(" | ", type.Alternatives.Take(8).Select(static alternative => MessageText.Term(alternative[0])));
		Error(item, DiagnosticCodes.GBLD0508, DiagnosticFactory.Clean(names, 200));
		_value = item.Value;
	}

	private bool HasTag(IReadOnlyList<TypeTerm> alternative, string tag)
		=> alternative.Any(term => term.Kind == TermKind.Tag
			? string.Equals(term.Text, tag, StringComparison.Ordinal)
			: _model.Named.TryGetValue(term, out Declaration? named) && named.Tags.Contains(tag));

	private IEnumerable<string> Tags(IReadOnlyList<TypeTerm> alternative)
	{
		foreach (TypeTerm term in alternative)
		{
			if (term.Kind == TermKind.Tag)
			{
				yield return term.Text;
			}
			else if (_model.Named.TryGetValue(term, out Declaration? named))
			{
				foreach (string tag in named.Tags)
				{
					yield return tag;
				}
			}
		}
	}

	private IEnumerable<object> CheckTerms(IReadOnlyList<TypeTerm> terms, Item item, int depth)
	{
		long before = _failures;
		Item current = item;
		foreach (TypeTerm term in terms)
		{
			Enter(current, depth);
			Charge(current, 1);
			_value = current.Value;
			if (term.Kind is TermKind.Literal or TermKind.Range or TermKind.Bound or TermKind.Pattern or TermKind.Length)
			{
				CheckConstraint(term, current);
			}
			else
			{
				yield return CheckShape(term, current, depth);
			}

			current = current with { Value = _value };
			if (Failed(before))
			{
				break;
			}
		}

		_value = current.Value;
	}
}
