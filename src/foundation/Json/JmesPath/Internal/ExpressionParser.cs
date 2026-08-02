// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Builds the tree of a JMESPath expression by recursive descent.
/// </summary>
/// <remarks>
/// <para>
/// The operators, loosest first: <c>|</c>, <c>||</c>, <c>&amp;&amp;</c>, the comparisons, <c>+ -</c>, <c>* / // %</c>, the
/// prefixes <c>! - +</c>, and the dots and brackets of a path. A <c>let</c> is an operand whose body reaches as far as it can.
/// </para>
/// <para>
/// A chain of one operator is read in a loop and kept in one node. Only nesting recurses, and every recursion passes
/// <see cref="Enter"/>. The height of the tree therefore grows with the nesting that <see cref="JmesPathOptions.MaxDepth"/>
/// bounds, never with the length of the expression.
/// </para>
/// </remarks>
internal sealed partial class ExpressionParser
{
	private readonly List<Token> _tokens;
	private readonly JmesPathOptions _options;
	private readonly IReadOnlyDictionary<string, FunctionSignature> _functions;
	private int _index;
	private int _depth;

	private ExpressionParser(
		List<Token> tokens,
		JmesPathOptions options,
		IReadOnlyDictionary<string, FunctionSignature> functions)
	{
		_tokens = tokens;
		_options = options;
		_functions = functions;
	}

	private Token Current => _tokens[_index];

	/// <summary>
	/// Parses an expression.
	/// </summary>
	/// <param name="expression">The expression text.</param>
	/// <param name="options">The limits.</param>
	/// <param name="functions">The functions the expression may call, by name.</param>
	/// <returns>The root of the tree.</returns>
	/// <exception cref="JmesPathException">Thrown when the expression cannot be parsed or exceeds a limit.</exception>
	public static SyntaxNode Parse(
		string expression,
		JmesPathOptions options,
		IReadOnlyDictionary<string, FunctionSignature> functions)
	{
		ExpressionParser parser = new(Lexer.Tokenize(expression, options.MaxExpressionLength), options, functions);
		SyntaxNode root = parser.ParseExpression();
		return parser.Current.Kind is TokenKind.End ? root : throw Unexpected(parser.Current);
	}

	/// <summary>
	/// Parses a complete expression: the whole text, or what a bracket, a comma or a <c>let</c> encloses.
	/// </summary>
	private SyntaxNode ParseExpression()
	{
		Enter();
		SyntaxNode node = ParsePipe();
		_depth--;
		return node;
	}

	private SyntaxNode ParsePipe()
	{
		SyntaxNode first = ParseOr();
		if (Current.Kind is not TokenKind.Pipe)
		{
			return first;
		}

		List<SyntaxNode> stages = [first];
		while (Accept(TokenKind.Pipe))
		{
			stages.Add(ParseOr());
		}

		return new PipeNode(stages);
	}

	private SyntaxNode ParseOr()
	{
		SyntaxNode first = ParseAnd();
		if (Current.Kind is not TokenKind.Or)
		{
			return first;
		}

		List<SyntaxNode> operands = [first];
		while (Accept(TokenKind.Or))
		{
			operands.Add(ParseAnd());
		}

		return new OrNode(operands);
	}

	private SyntaxNode ParseAnd()
	{
		SyntaxNode first = ParseComparison();
		if (Current.Kind is not TokenKind.And)
		{
			return first;
		}

		List<SyntaxNode> operands = [first];
		while (Accept(TokenKind.And))
		{
			operands.Add(ParseComparison());
		}

		return new AndNode(operands);
	}

	private SyntaxNode ParseComparison()
	{
		SyntaxNode first = ParseAdditive();
		List<ComparisonStep> steps = [];
		while (true)
		{
			ComparisonOperator? @operator = Current.Kind switch
			{
				TokenKind.Equal => ComparisonOperator.Equal,
				TokenKind.NotEqual => ComparisonOperator.NotEqual,
				TokenKind.Less => ComparisonOperator.Less,
				TokenKind.LessOrEqual => ComparisonOperator.LessOrEqual,
				TokenKind.Greater => ComparisonOperator.Greater,
				TokenKind.GreaterOrEqual => ComparisonOperator.GreaterOrEqual,
				_ => null,
			};
			if (@operator is null)
			{
				return steps.Count == 0 ? first : new ComparisonNode(first, steps);
			}

			_index++;
			steps.Add(new(@operator.Value, ParseAdditive()));
		}
	}

	private SyntaxNode ParseAdditive()
	{
		SyntaxNode first = ParseMultiplicative();
		List<ArithmeticStep> steps = [];
		while (true)
		{
			ArithmeticOperator? @operator = Current.Kind switch
			{
				TokenKind.Plus => ArithmeticOperator.Add,
				TokenKind.Minus => ArithmeticOperator.Subtract,
				_ => null,
			};
			if (@operator is null)
			{
				return steps.Count == 0 ? first : new ArithmeticNode(first, steps);
			}

			_index++;
			steps.Add(new(@operator.Value, ParseMultiplicative()));
		}
	}

	private SyntaxNode ParseMultiplicative()
	{
		SyntaxNode first = ParseUnary();
		List<ArithmeticStep> steps = [];
		while (true)
		{
			// A star here follows a complete operand, so it multiplies; where an operand starts, it is a wildcard.
			ArithmeticOperator? @operator = Current.Kind switch
			{
				TokenKind.Star or TokenKind.Multiply => ArithmeticOperator.Multiply,
				TokenKind.Divide => ArithmeticOperator.Divide,
				TokenKind.IntegerDivide => ArithmeticOperator.IntegerDivide,
				TokenKind.Modulo => ArithmeticOperator.Modulo,
				_ => null,
			};
			if (@operator is null)
			{
				return steps.Count == 0 ? first : new ArithmeticNode(first, steps);
			}

			_index++;
			steps.Add(new(@operator.Value, ParseUnary()));
		}
	}

	private SyntaxNode ParseUnary()
	{
		TokenKind prefix = Current.Kind;
		if (prefix is not (TokenKind.Not or TokenKind.Minus or TokenKind.Plus))
		{
			return ParsePath();
		}

		_index++;
		Enter();
		SyntaxNode operand = ParseUnary();
		_depth--;
		return prefix switch
		{
			TokenKind.Not => new NotNode(operand),
			TokenKind.Minus => new NegateNode(operand),
			_ => new PlusNode(operand),
		};
	}

	/// <summary>
	/// Goes one level of nesting down.
	/// </summary>
	private void Enter()
	{
		// The stack check protects a host that raises the depth limit beyond what its threads can hold.
		if (++_depth > _options.MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
		{
			throw JmesPathErrors.Limit(string.Create(
				CultureInfo.InvariantCulture,
				$"The expression is nested more than {Math.Min(_depth - 1, _options.MaxDepth)} levels deep."));
		}
	}

	private bool Accept(TokenKind kind)
	{
		if (Current.Kind != kind)
		{
			return false;
		}

		_index++;
		return true;
	}

	private Token Expect(TokenKind kind)
	{
		Token token = Current;
		return Accept(kind) ? token : throw Unexpected(token);
	}

	private static JmesPathException Unexpected(Token token)
		=> JmesPathErrors.Syntax(
			token.Kind is TokenKind.End ? "The expression ends too early." : $"A {token.Kind} token is not allowed here.",
			token.Position);
}
