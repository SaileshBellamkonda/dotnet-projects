// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Parsing;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Reads one expression.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="operators">The count of the outermost expression.</param>
/// <remarks>
/// <para>
/// The operators wait on a stack until one that binds looser follows. A nested expression is a frame of its own, so
/// nothing here calls itself. The expression ends before the first token that cannot go on with it.
/// </para>
/// </remarks>
internal sealed class ExpressionParser(DocumentParser document, OperatorCount operators) : SyntaxFrame
{
	private const int UNARY = 8;
	private const int MAX_FUNCTION_NAME = 1024;

	private readonly Stack<LodeNode> _operands = new();
	private readonly Stack<(string Symbol, int Binding, TextPosition At, TextPosition Right)> _waiting = new();
	private List<LodeNode> _arguments = [];
	private LodeNode _target = new LodeNull();
	private LodeNode _whenTrue = new LodeNull();
	private TextPosition _at;
	private string? _callee;
	private TextPosition _calleeAt;
	private State _state;

	private enum State
	{
		Operand,
		Primary,
		Group,
		Argument,
		Index,
		WhenTrue,
		WhenFalse,
		Postfix,
		Operator,
		Done,
	}

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		bool more = Resume(ref parser);
		while (more)
		{
			more = _state switch
			{
				State.Operand => ReadOperand(ref parser),
				State.Postfix => ReadPostfix(ref parser),
				State.Operator => ReadOperator(ref parser),
				_ => false,
			};
		}
	}

	private static int Binding(ReadOnlySpan<byte> symbol)
		=> symbol.Length switch
		{
			1 => symbol[0] switch
			{
				(byte)'<' or (byte)'>' => 5,
				(byte)'+' or (byte)'-' => 6,
				(byte)'*' or (byte)'/' or (byte)'%' => 7,
				_ => 0,
			},
			2 => (symbol[0], symbol[1]) switch
			{
				((byte)'?', (byte)'?') => 1,
				((byte)'|', (byte)'|') => 2,
				((byte)'&', (byte)'&') => 3,
				((byte)'=', (byte)'=') or ((byte)'!', (byte)'=') => 4,
				((byte)'<', (byte)'=') or ((byte)'>', (byte)'=') or ((byte)'=', (byte)'~') => 5,
				_ => 0,
			},
			_ => 0,
		};

	// Takes what the last frame or value gave, and says whether the loop goes on.
	private bool Resume(ref Parser parser)
		=> _state switch
		{
			State.Primary => Push(parser.Value),
			State.Group => Close(ref parser, TokenKind.RightParenthesis, "')'") && Push(parser.Value),
			State.Argument => NextArgument(ref parser),
			State.Index => Close(ref parser, TokenKind.RightBracket, "']'") && Step(ref parser, new IndexNode(_at, _target, parser.Value)),
			State.WhenTrue => ReadWhenFalse(ref parser),
			State.WhenFalse => Finish(ref parser),
			_ => true,
		};

	private bool Push(LodeNode operand)
	{
		_operands.Push(operand);
		_callee = null;
		_state = State.Postfix;
		return true;
	}

	private bool Step(ref Parser parser, LodeDeferred part)
		=> document.Accept(ref parser, part) && Push(part);

	private static bool Close(ref Parser parser, TokenKind closer, string expected)
	{
		if (parser.Token.Kind != closer)
		{
			return parser.Expected(expected);
		}

		parser.Advance();
		return true;
	}

	// A nested expression runs next, and this one goes on in the state given.
	private bool Nest(ref Parser parser, State state, int depth)
	{
		_state = state;
		parser.Push(new ExpressionParser(document, operators) { Depth = depth });
		return false;
	}

	private bool ReadValue(ref Parser parser, int depth)
	{
		_state = State.Primary;
		parser.ReadValueAt(depth);
		return false;
	}

	private bool ReadOperand(ref Parser parser)
	{
		Token token = parser.Token;
		if (parser.IsOperator("!"u8) || parser.IsOperator("-"u8))
		{
			if (!operators.Add(ref parser, token.Start))
			{
				return false;
			}

			_waiting.Push((parser.IsOperator("!"u8) ? "!" : "-", UNARY, token.Start, token.Start));
			parser.Advance();
			return true;
		}

		if (parser.IsOperator("$"u8))
		{
			parser.Advance();
			return Step(ref parser, new ReferenceNode(token.Start, "$"));
		}

		return token.Kind switch
		{
			TokenKind.LeftParenthesis => ReadGroup(ref parser),
			TokenKind.LeftBracket => ReadBracket(ref parser),
			TokenKind.Identifier => ReadName(ref parser),
			TokenKind.LeftBrace or TokenKind.At or TokenKind.TemplateString => ReadValue(ref parser, Depth),
			TokenKind.QuotedString or TokenKind.RawString or TokenKind.MultilineString or TokenKind.Integer or TokenKind.Number
				or TokenKind.Duration or TokenKind.Date or TokenKind.Time or TokenKind.Timestamp or TokenKind.Bytes => ReadValue(ref parser, Depth),
			_ => parser.Expected("an expression"),
		};
	}

	private bool ReadGroup(ref Parser parser)
	{
		if (!parser.CheckDepth(Depth, parser.Token.Start))
		{
			return false;
		}

		parser.Advance();
		return Nest(ref parser, State.Group, Depth + 1);
	}

	private bool ReadBracket(ref Parser parser)
	{
		Token next = parser.Peek();
		if (next.Kind != TokenKind.Identifier || !parser.Raw(next).SequenceEqual("for"u8))
		{
			return ReadValue(ref parser, Depth);
		}

		if (!parser.CheckDepth(Depth, parser.Token.Start))
		{
			return false;
		}

		_state = State.Primary;
		parser.Push(new ComprehensionFrame(document, operators) { Depth = Depth + 1 });
		return false;
	}

	private bool ReadName(ref Parser parser)
	{
		Token token = parser.Token;
		ReadOnlySpan<byte> word = parser.Raw(token);
		if (word.SequenceEqual("null"u8) || word.SequenceEqual("true"u8) || word.SequenceEqual("false"u8))
		{
			return ReadValue(ref parser, Depth);
		}

		if (!parser.CheckName(token.ByteLength, token.Start))
		{
			return false;
		}

		string name = parser.Text(token);
		parser.Advance();
		if (!Step(ref parser, new ReferenceNode(token.Start, name)))
		{
			return false;
		}

		_callee = name;
		_calleeAt = token.Start;
		return true;
	}

	private bool ReadPostfix(ref Parser parser)
	{
		Token token = parser.Token;
		bool glued = !token.SpaceBefore;
		if (glued && token.Kind == TokenKind.Dot)
		{
			return ReadMember(ref parser);
		}

		if (glued && token.Kind == TokenKind.LeftBracket)
		{
			if (!operators.Add(ref parser, token.Start) || !parser.CheckDepth(Depth, token.Start))
			{
				return false;
			}

			parser.Advance();
			_at = token.Start;
			_target = _operands.Pop();
			return Nest(ref parser, State.Index, Depth + 1);
		}

		if (glued && token.Kind == TokenKind.LeftParenthesis && _callee is not null)
		{
			return ReadCall(ref parser);
		}

		_state = State.Operator;
		return true;
	}

	private bool ReadMember(ref Parser parser)
	{
		TextPosition dot = parser.Token.Start;
		parser.Advance();
		if (parser.Token.Kind != TokenKind.Identifier || parser.Token.SpaceBefore)
		{
			return parser.Expected("a member name");
		}

		if (!operators.Add(ref parser, dot) || !parser.CheckName(parser.Token.ByteLength, parser.Token.Start))
		{
			return false;
		}

		string name = parser.Text(parser.Token);
		string? callee = _callee is null ? null : _callee + "." + name;
		parser.Advance();
		if (!Step(ref parser, new MemberNode(dot, _operands.Pop(), name)))
		{
			return false;
		}

		// A longer name names no function, and the names of a long chain are not built up.
		_callee = callee?.Length <= MAX_FUNCTION_NAME ? callee : null;
		return true;
	}

	private bool ReadCall(ref Parser parser)
	{
		if (!parser.CheckDepth(Depth, parser.Token.Start))
		{
			return false;
		}

		parser.Advance();

		// What was read as a reference and its members is the name of the function.
		_operands.Pop();
		_arguments = [];
		if (parser.Token.Kind == TokenKind.RightParenthesis)
		{
			parser.Advance();
			return Step(ref parser, new CallNode(_calleeAt, _callee ?? string.Empty, _arguments));
		}

		return Nest(ref parser, State.Argument, Depth + 1);
	}

	private bool NextArgument(ref Parser parser)
	{
		_arguments.Add(parser.Value);
		if (parser.Token.Kind == TokenKind.Comma)
		{
			parser.Advance();
			return Nest(ref parser, State.Argument, Depth + 1);
		}

		return Close(ref parser, TokenKind.RightParenthesis, "',' or ')'")
			&& Step(ref parser, new CallNode(_calleeAt, _callee ?? string.Empty, _arguments));
	}

	private bool ReadOperator(ref Parser parser)
	{
		if (parser.Token.Kind == TokenKind.Directive)
		{
			parser.SplitRemainder();
		}

		Token token = parser.Token;
		ReadOnlySpan<byte> raw = parser.Raw(token);
		if (token.Kind is TokenKind.Integer or TokenKind.Number or TokenKind.Duration && raw[0] == '-')
		{
			return parser.Fail(DiagnosticCodes.GBLD0208, token.Start);
		}

		if (parser.IsOperator("?"u8))
		{
			if (!operators.Add(ref parser, token.Start) || !Reduce(ref parser, 1))
			{
				return false;
			}

			parser.Advance();
			_at = token.Start;
			return Nest(ref parser, State.WhenTrue, Depth);
		}

		int binding = token.Kind == TokenKind.Operator ? Binding(raw) : 0;
		if (binding == 0)
		{
			return Finish(ref parser);
		}

		if (parser.IsOperator("-"u8))
		{
			Token next = parser.Peek();
			if (next.Kind != TokenKind.Error && !(token.SpaceBefore && next.SpaceBefore))
			{
				return parser.Fail(DiagnosticCodes.GBLD0208, token.Start);
			}
		}

		if (!operators.Add(ref parser, token.Start) || !Reduce(ref parser, binding))
		{
			return false;
		}

		string symbol = Encoding.ASCII.GetString(parser.Raw(token));
		parser.Advance();
		_waiting.Push((symbol, binding, token.Start, parser.Token.Start));
		_state = State.Operand;
		return true;
	}

	// Applies the waiting operators that bind at least as tight as the next one.
	private bool Reduce(ref Parser parser, int binding)
	{
		while (_waiting.TryPeek(out (string Symbol, int Binding, TextPosition At, TextPosition Right) top) && top.Binding >= binding)
		{
			_waiting.Pop();
			LodeNode right = _operands.Pop();
			LodeDeferred part = top.Binding == UNARY
				? new UnaryNode(top.At, top.Symbol, right)
				: new BinaryNode(top.At, top.Symbol, _operands.Pop(), right) { RightBegin = top.Right };
			if (!document.Accept(ref parser, part))
			{
				return false;
			}

			_operands.Push(part);
		}

		return true;
	}

	private bool ReadWhenFalse(ref Parser parser)
	{
		_whenTrue = parser.Value;
		if (parser.Token.Kind != TokenKind.Colon)
		{
			return parser.Expected("':'");
		}

		parser.Advance();
		return Nest(ref parser, State.WhenFalse, Depth);
	}

	private bool Finish(ref Parser parser)
	{
		LodeNode result;
		if (_state == State.WhenFalse)
		{
			ConditionalNode choice = new(_at, _operands.Pop(), _whenTrue, parser.Value);
			if (!document.Accept(ref parser, choice))
			{
				return false;
			}

			result = choice;
		}
		else if (Reduce(ref parser, 1))
		{
			result = _operands.Pop();
		}
		else
		{
			return false;
		}

		_state = State.Done;
		parser.Return(result);
		return false;
	}
}
