// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// A variable that a <c>let</c> binds, and the variables bound outside it.
/// </summary>
/// <param name="Name">The name without the dollar sign.</param>
/// <param name="Value">The value.</param>
/// <param name="Outer">The enclosing variables.</param>
internal sealed record Scope(string Name, Value Value, Scope? Outer);

/// <summary>
/// One evaluation of a parsed expression, which holds its document and counts its work.
/// </summary>
/// <remarks>
/// <para>
/// Work is every node that runs and every value and character that the evaluation reads item by item, produces or writes. An
/// instance serves one evaluation and is not thread-safe; the trees it runs are immutable and shared.
/// </para>
/// </remarks>
internal sealed partial class Evaluator
{
	private readonly JmesPathOptions _options;
	private readonly IReadOnlyDictionary<string, IJmesPathFunction> _functions;
	private readonly Value _document;
	private long _work;

	/// <summary>
	/// Initializes a new instance of the <see cref="Evaluator"/> class.
	/// </summary>
	/// <param name="options">The limits.</param>
	/// <param name="functions">The custom functions by name.</param>
	/// <param name="document">The document.</param>
	/// <param name="work">The work that earlier evaluations did against the same limit.</param>
	public Evaluator(JmesPathOptions options, IReadOnlyDictionary<string, IJmesPathFunction> functions, JsonElement document, long work = 0)
	{
		_work = work;
		_options = options;
		_functions = functions;
		_document = Value.From(document);
	}

	/// <summary>
	/// Gets the deepest value an evaluation may build: the document, wrapped by as many levels as an expression may nest.
	/// </summary>
	/// <value>The number of levels.</value>
	public int MaxValueDepth => (int)Math.Min((long)_options.MaxDocumentDepth + _options.MaxDepth, int.MaxValue);

	/// <summary>
	/// Gets the work counted so far.
	/// </summary>
	/// <value>The number of units.</value>
	public long Work => _work;

	/// <summary>
	/// Evaluates the root of a tree against the document.
	/// </summary>
	/// <param name="root">The root.</param>
	/// <returns>The result.</returns>
	/// <exception cref="JmesPathException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public Value Run(SyntaxNode root)
		=> Evaluate(root, _document, null);

	/// <summary>
	/// Counts work.
	/// </summary>
	/// <param name="units">The units to add.</param>
	/// <exception cref="JmesPathException">Thrown when the evaluation has done more work than it may.</exception>
	public void Charge(long units)
	{
		// The total stops growing once it is over the limit, so that it cannot wrap around.
		if (_work > _options.MaxWork || (_work += units) > _options.MaxWork)
		{
			throw JmesPathErrors.Limit(string.Create(
				CultureInfo.InvariantCulture,
				$"The evaluation needs more than {_options.MaxWork} units of work."));
		}
	}

	/// <summary>
	/// Evaluates a node.
	/// </summary>
	/// <param name="node">The node.</param>
	/// <param name="current">The current node of the expression.</param>
	/// <param name="scope">The variables bound here.</param>
	/// <returns>The value.</returns>
	/// <exception cref="JmesPathException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public Value Evaluate(SyntaxNode node, Value current, Scope? scope)
	{
		Charge(1);
		if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
		{
			throw JmesPathErrors.Limit("The evaluation is nested too deeply.");
		}

		return node switch
		{
			CurrentNode => current,
			RootNode => _document,
			FieldNode field => Property(current, field.Name),
			VariableNode variable => Read(variable.Name, scope),
			LiteralNode literal => Value.From(literal.Value),
			StringNode text => Value.String(text.Value),
			IndexNode index => Element(current, index.Index),
			SequenceNode sequence => Follow(sequence.Steps, 1, Evaluate(sequence.Steps[0], current, scope), scope),
			ProjectionNode projection => Project(projection, current, scope),
			MultiSelectListNode list => SelectList(list, current, scope),
			MultiSelectHashNode hash => SelectHash(hash, current, scope),
			FunctionNode function => Call(function, current, scope),
			LetNode let => Evaluate(let.Body, current, Bind(let, current, scope)),
			NotNode not => Value.Boolean(!IsTruthy(Evaluate(not.Operand, current, scope))),
			NegateNode negate => Sign(Evaluate(negate.Operand, current, scope), negate: true),
			PlusNode plus => Sign(Evaluate(plus.Operand, current, scope), negate: false),
			ArithmeticNode arithmetic => Calculate(arithmetic, current, scope),
			ComparisonNode comparison => Compare(comparison, current, scope),
			AndNode and => EvaluateAnd(and, current, scope),
			OrNode or => EvaluateOr(or, current, scope),
			PipeNode pipe => Pipe(pipe, current, scope),
			// The parser places an expression reference only among the arguments of a call, which are not evaluated here.
			_ => throw JmesPathErrors.InvalidType("An expression reference is only a function argument."),
		};
	}

	/// <summary>
	/// Runs the steps of a sequence from the given one: what follows a dot or a bracket of <c>null</c> is <c>null</c>.
	/// </summary>
	private Value Follow(IReadOnlyList<SyntaxNode> steps, int first, Value value, Scope? scope)
	{
		for (int index = first; index < steps.Count && !value.IsNull; index++)
		{
			value = Evaluate(steps[index], value, scope);
		}

		return value;
	}

	private Value Pipe(PipeNode pipe, Value current, Scope? scope)
	{
		foreach (SyntaxNode stage in pipe.Stages)
		{
			current = Evaluate(stage, current, scope);
		}

		return current;
	}

	private Value SelectList(MultiSelectListNode list, Value current, Scope? scope)
	{
		Value[] items = new Value[list.Items.Count];
		for (int index = 0; index < items.Length; index++)
		{
			items[index] = Evaluate(list.Items[index], current, scope);
		}

		Charge(items.Length);
		return Value.Array(items);
	}

	private Value SelectHash(MultiSelectHashNode hash, Value current, Scope? scope)
	{
		OrderedDictionary<string, Value> entries = new(StringComparer.Ordinal);
		foreach (HashEntry entry in hash.Entries)
		{
			Charge(1 + entry.Key.Length);
			entries[entry.Key] = Evaluate(entry.Value, current, scope);
		}

		return Value.Object(entries);
	}

	private Scope? Bind(LetNode let, Value current, Scope? outer)
	{
		// Every value is evaluated outside the let, so one binding does not see another.
		Scope? scope = outer;
		foreach (LetBinding binding in let.Bindings)
		{
			scope = new(binding.Name, Evaluate(binding.Value, current, outer), scope);
		}

		return scope;
	}

	private Value Read(string name, Scope? scope)
	{
		for (; scope is not null; scope = scope.Outer)
		{
			Charge(1);
			if (string.Equals(scope.Name, name, StringComparison.Ordinal))
			{
				return scope.Value;
			}
		}

		throw JmesPathErrors.UndefinedVariable(name);
	}
}
