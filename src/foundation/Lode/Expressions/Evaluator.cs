// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Computes the data of a parsed document.
/// </summary>
/// <remarks>
/// <para>
/// Each step of an evaluation is an iterator that yields the steps it needs, and one loop runs them. Nothing calls itself,
/// so the nesting of a document cannot exhaust the stack.
/// </para>
/// </remarks>
/// <param name="options">The options.</param>
/// <param name="budget">What the operation may spend.</param>
internal sealed partial class Evaluator(LodeEvaluationOptions options, EvaluationLimits budget)
{
	private readonly LodeEvaluationOptions _options = options;
	private readonly EvaluationLimits _budget = budget;
	private readonly List<string> _followed = [];
	private readonly Measures _measures = new();
	// The token of the run that is in progress, for the steps, which are iterators.
	private CancellationToken _cancellationToken;
	private LodeNode _result = new LodeNull();
	private Cell? _place;
	private TextPosition _expression;
	private int _depth;
	private int _peak;
	private long _work;

	/// <summary>Gets the warnings of the imported documents.</summary>
	/// <value>In the order in which they are read.</value>
	internal List<LodeDiagnostic> Warnings { get; } = [];

	private LodeLimits Limits => _budget.Limits;

	/// <summary>Evaluates a document, after checking its names.</summary>
	/// <param name="root">The tree of the document.</param>
	/// <param name="document">The document.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the data.</returns>
	/// <exception cref="EvaluationException">Thrown at the first error.</exception>
	/// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
	public ValueTask<LodeNode> RunAsync(LodeNode root, SourceDocument document, CancellationToken cancellationToken = default)
		=> DriveAsync(EvaluateDocument(root, document), cancellationToken);

	/// <summary>Evaluates one part of a document that was checked, with the names of a scope.</summary>
	/// <param name="node">The part.</param>
	/// <param name="scope">The names it sees.</param>
	/// <param name="depth">The levels of evaluation that are in progress around it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the value.</returns>
	/// <exception cref="EvaluationException">Thrown at the first error.</exception>
	/// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
	public ValueTask<LodeNode> EvaluateInAsync(LodeNode node, Scope scope, int depth, CancellationToken cancellationToken = default)
	{
		_depth = depth;
		_peak = depth;
		_followed.Clear();
		return DriveAsync(Demand(new Cell(node, scope, 1, "rule"), default), cancellationToken);
	}

	/// <summary>Gets the imported documents that were read.</summary>
	/// <value>By their <c>import</c> entry.</value>
	internal Dictionary<ImportNode, (LodeNode Root, SourceDocument Document)> Imported { get; } = new(ReferenceEqualityComparer.Instance);

	private async ValueTask<LodeNode> DriveAsync(IEnumerable<object> first, CancellationToken cancellationToken)
	{
		_cancellationToken = cancellationToken;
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
				else if (step.Current is Pending pending)
				{
					await pending.Work().ConfigureAwait(false);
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

		return _result;
	}

	// The root is a cell of its own, so that $ and the names of the root map reach it.
	private IEnumerable<object> EvaluateDocument(LodeNode root, SourceDocument document)
	{
		NameCheck.Run(root, _options.HostFunctions, document);
		Scope outer = new(null, document);
		Cell cell = new(root, outer, 1, "$");
		outer.Root = cell;
		yield return Demand(cell, default);
	}

	private static EvaluationException Error(Scope scope, string code, TextPosition at, params ReadOnlySpan<string> values)
		=> new(scope.Document.Report(code, at, values));

	// One operation, and one more for every 64 units that it reads or produces.
	private void Charge(Scope scope, long units)
		=> ChargeSteps(scope, 1 + (units / 64));

	private void ChargeSteps(Scope scope, long steps)
	{
		if ((++_work & 1023) == 0)
		{
			_cancellationToken.ThrowIfCancellationRequested();
		}

		if (!_budget.TryCountSteps(steps))
		{
			throw Error(scope, _budget.StepCode, _expression, Text(_budget.MaxSteps));
		}
	}

	private void Count(Scope scope, long values, TextPosition at)
	{
		if (!_budget.TryCountNodes(values))
		{
			throw Error(scope, DiagnosticCodes.GBLD0012, at, Text(Limits.MaxNodes));
		}
	}

	private static string Text(long value)
		=> value.ToString(CultureInfo.InvariantCulture);

	// Enters an evaluation that is in progress inside the others.
	private void Enter(Scope scope, LodeDeferred part, int levels)
	{
		_depth += levels + part.Groups;
		if (_depth > Limits.MaxEvaluationDepth)
		{
			throw Error(scope, DiagnosticCodes.GBLD0028, part.Begin, Text(Limits.MaxEvaluationDepth));
		}

		_peak = Math.Max(_peak, _depth);
	}

	private void Leave(LodeDeferred part, int levels)
		=> _depth -= levels + part.Groups;

	// Computes the value of a cell once, and counts what it took again at each later use.
	private IEnumerable<object> Demand(Cell cell, TextPosition at, Scope? requester = null)
	{
		if (cell.Value is { } known)
		{
			if (_depth + cell.Depth > Limits.MaxEvaluationDepth)
			{
				throw Error(requester ?? cell.Scope, DiagnosticCodes.GBLD0028, at, Text(Limits.MaxEvaluationDepth));
			}

			_peak = Math.Max(_peak, _depth + cell.Depth);
			_result = known;
			yield break;
		}

		if (cell.Busy)
		{
			throw Error(requester ?? cell.Scope, DiagnosticCodes.GBLD0402, at, Cycle(cell.Name));
		}

		cell.Busy = true;
		_followed.Add(cell.Name);
		int peak = _peak;
		_peak = _depth;
		yield return cell.Node is LodeMap or LodeScope ? EvaluateMap(cell) : Evaluate(cell.Node, cell.Scope, cell.Level);
		cell.Value = _result;
		cell.Busy = false;
		cell.Depth = _peak - _depth;
		_peak = Math.Max(peak, _peak);
		_followed.RemoveAt(_followed.Count - 1);
	}

	// The names from the one that is reached again to the one that reaches it, the longest ones left out.
	private string Cycle(string name)
	{
		int start = Math.Max(0, _followed.LastIndexOf(name));
		IEnumerable<string> names = _followed.Skip(Math.Max(start, _followed.Count - 8)).Append(name);
		return DiagnosticFactory.Clean(string.Join(" -> ", names), 200);
	}

	// Computes a value that stands at a nesting level.
	private IEnumerable<object> Evaluate(LodeNode node, Scope scope, int level)
	{
		if (node is LodeDeferred part)
		{
			return EvaluatePart(part, scope, level);
		}

		return node switch
		{
			LodeMap => EvaluateMap(new Cell(node, scope, level, string.Empty)),
			LodeList list => EvaluateList(list, scope, level),
			LodeTagged { Payload: { } payload } tagged => EvaluateTagged(tagged.Name, payload, scope, level),
			_ => Constant(node),
		};
	}

	private IEnumerable<object> Constant(LodeNode node)
	{
		_result = node;
		yield break;
	}

	private IEnumerable<object> EvaluatePart(LodeDeferred part, Scope scope, int level)
	{
		TextPosition outer = _expression;
		if (part.ExpressionStart is { } start)
		{
			_expression = start;
		}

		yield return part switch
		{
			ReferenceNode or MemberNode or IndexNode => EvaluateReference(part, scope, level),
			UnaryNode unary => EvaluateUnary(unary, scope, level),
			BinaryNode binary => EvaluateBinary(binary, scope, level),
			ConditionalNode choice => EvaluateConditional(choice, scope, level),
			CallNode call => EvaluateCall(call, scope, level),
			ComprehensionNode loop => EvaluateComprehension(loop, scope, level),
			TemplateNode template => EvaluateTemplate(template, scope, level),
			LodeStandardTag tag => EvaluateStandardTag(tag, scope, level),
			SpreadNode spread => EvaluateSpread(spread, scope, level),
			LetNode let => Evaluate(let.Value, scope, level),
			ImportNode import => EvaluateImport(import, scope, level),
			LodeScope => EvaluateMap(new Cell(part, scope, level, string.Empty)),
			_ => throw new InvalidOperationException("The part cannot be evaluated."),
		};
		_expression = outer;
	}

	private IEnumerable<object> EvaluateSpread(SpreadNode spread, Scope scope, int level)
	{
		Enter(scope, spread, 1);
		yield return Evaluate(spread.Value, scope, level);
		Charge(scope, 0);
		Leave(spread, 1);
	}

	private IEnumerable<object> EvaluateTagged(string name, LodeNode payload, Scope scope, int level)
	{
		yield return Evaluate(payload, scope, level + 1);
		_result = new LodeTagged(name, _result);
	}

	private IEnumerable<object> EvaluateList(LodeList list, Scope scope, int level)
	{
		List<LodeNode> items = [];
		foreach (LodeNode item in list.Items)
		{
			if (item is SpreadNode spread)
			{
				yield return Evaluate(spread, scope, level + 1);
				if (_result is not LodeList added)
				{
					throw Error(scope, DiagnosticCodes.GBLD0409, spread.At, _result.Kind.ToString());
				}

				Copy(scope, added.Items, level + 1, spread.At);
				items.AddRange(added.Items);
			}
			else
			{
				yield return Evaluate(item, scope, level + 1);
				items.Add(_result);
			}
		}

		_result = new LodeList(items);
	}

	// The map of the cell is computed entry by entry, in the order of the document.
	private IEnumerable<object> EvaluateMap(Cell cell)
	{
		MapState map = cell.Map ??= new MapState(cell.Node, cell.Scope, cell.Level);
		Dictionary<string, (LodeNode Value, TextPosition? Spread)> entries = new(StringComparer.Ordinal);
		List<string> order = [];
		foreach ((string? key, Cell entry) in map.Entries)
		{
			SpreadNode? spread = entry.Node as SpreadNode;
			yield return Demand(entry, default);
			if (key is not null)
			{
				if (entries.TryGetValue(key, out (LodeNode Value, TextPosition? Spread) earlier))
				{
					// Two written keys never collide, so the earlier entry came from a spread and this key is the second.
					throw Error(map.Scope, DiagnosticCodes.GBLD0302, map.KeyPosition(key), key);
				}

				entries.Add(key, (_result, null));
				order.Add(key);
			}
			else if (spread is not null)
			{
				if (_result is not LodeMap added)
				{
					throw Error(map.Scope, DiagnosticCodes.GBLD0409, spread.At, _result.Kind.ToString());
				}

				Copy(map.Scope, added.Entries.Select(static pair => pair.Value), cell.Level + 1, spread.At);
				foreach ((string name, LodeNode value) in added.Entries)
				{
					if (!entries.TryAdd(name, (value, spread.At)))
					{
						throw Error(map.Scope, DiagnosticCodes.GBLD0302, spread.At, name);
					}

					order.Add(name);
				}
			}
		}

		KeyValuePair<string, LodeNode>[] result = new KeyValuePair<string, LodeNode>[order.Count];
		for (int index = 0; index < result.Length; index++)
		{
			result[index] = new(order[index], entries[order[index]].Value);
		}

		_result = new LodeMap(result);
	}

	// Counts the values that are copied into a level, before they are.
	private void Copy(Scope scope, IEnumerable<LodeNode> values, int level, TextPosition at)
	{
		foreach (LodeNode value in values)
		{
			Copy(scope, value, level, at);
		}
	}

	private void Copy(Scope scope, LodeNode value, int level, TextPosition at)
	{
		Measure measure = _measures.Of(value);
		if (level + measure.Levels - 1 > Limits.MaxDepth)
		{
			throw Error(scope, DiagnosticCodes.GBLD0011, at, Text(Limits.MaxDepth));
		}

		Count(scope, measure.Values, at);
	}

	private IEnumerable<object> EvaluateReference(LodeDeferred part, Scope scope, int level)
	{
		yield return Locate(part, scope);

		// Following the reference is a level of evaluation of its own, so a chain of references is bounded.
		Enter(scope, part, 1);
		// Locate leaves the cell that it found in _place.
		yield return Demand(_place!, part.At, scope);
		Leave(part, 1);
		Measure measure = _measures.Of(_result);
		Charge(scope, measure.Units);
		Copy(scope, _result, level, part.At);
	}

	// Finds the cell that a name and its steps lead to, without computing more than the steps need.
	private IEnumerable<object> Locate(LodeNode node, Scope scope)
	{
		switch (node)
		{
			case ReferenceNode reference:
				Enter(scope, reference, 1);
				// A document that is evaluated has a root cell.
				_place = reference.Name == "$" ? scope.Root! : scope.Find(reference.Name) ?? throw Error(scope, DiagnosticCodes.GBLD0401, reference.At, reference.Name);
				Leave(reference, 1);
				break;
			case MemberNode member:
				Enter(scope, member, 1);
				yield return Locate(member.Target, scope);
				// Locate leaves the cell of the target in _place.
				yield return Step(_place!, new LodeString(member.Name), scope, member.At);
				Leave(member, 1);
				break;
			case IndexNode index:
				Enter(scope, index, 1);
				yield return Locate(index.Target, scope);
				// Locate leaves the cell of the target in _place.
				Cell target = _place!;
				yield return Evaluate(index.Index, scope, 1);
				yield return Step(target, _result, scope, index.At);
				Leave(index, 1);
				break;
			default:
				yield return Evaluate(node, scope, 1);
				_place = new Cell(_result, scope);
				break;
		}
	}

	// Takes one step from a cell to the cell of a key or element.
	private IEnumerable<object> Step(Cell target, LodeNode key, Scope scope, TextPosition at)
	{
		Charge(scope, 0);
		if (target.Value is null && target.Node is LodeMap or LodeScope && key is LodeString written)
		{
			MapState map = target.Map ??= new MapState(target.Node, target.Scope, target.Level);
			if (map.Key(written.Value) is { } cell)
			{
				_place = cell;
				yield break;
			}

			// A spread also adds keys to the map.
			foreach (Cell spread in map.Spreads)
			{
				yield return Demand(spread, at, scope);
				if (_result is LodeMap added && added.TryGetValue(written.Value, out LodeNode? found))
				{
					_place = new Cell(found, scope);
					yield break;
				}
			}

			throw Missing(scope, key, at);
		}

		if (target.Value is null && target.Node is LodeList list && key is LodeInteger number && (target.Items is not null || !list.Items.Any(static item => item is SpreadNode)))
		{
			target.Items ??= [.. list.Items.Select(item => new Cell(item, target.Scope, target.Level + 1, target.Name))];
			_place = number.Value >= 0 && number.Value < target.Items.Length ? target.Items[(int)number.Value] : throw Missing(scope, key, at);
			yield break;
		}

		yield return Demand(target, at, scope);
		LodeNode? value = null;
		if (_result is LodeMap entries && key is LodeString text)
		{
			entries.TryGetValue(text.Value, out value);
		}
		else if (_result is LodeList items && key is LodeInteger index && index.Value >= 0 && index.Value < items.Items.Count)
		{
			value = items.Items[(int)index.Value];
		}

		_place = new Cell(value ?? throw Missing(scope, key, at), scope);
	}

	private static EvaluationException Missing(Scope scope, LodeNode key, TextPosition at)
	{
		string name = key switch
		{
			LodeString text => DiagnosticFactory.Clean(text.Value, 80),
			LodeInteger number => Measures.Digits(number.Value),
			_ => key.Kind.ToString(),
		};
		return Error(scope, DiagnosticCodes.GBLD0408, at, name);
	}

	// Work that the loop awaits between two steps.
	private sealed class Pending(Func<Task> work)
	{
		public Func<Task> Work { get; } = work;
	}
}
