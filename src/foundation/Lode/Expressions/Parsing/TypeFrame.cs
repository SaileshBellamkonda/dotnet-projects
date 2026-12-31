// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Parsing;

/// <summary>
/// One type: terms joined by <c>&amp;</c> and <c>|</c>.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="operators">The count of the outermost type.</param>
/// <remarks>
/// <para>
/// Evaluation leaves types out; a schema validator uses what is read here.
/// </para>
/// </remarks>
internal sealed class TypeFrame(DocumentParser document, OperatorCount operators) : SyntaxFrame
{
	private State _state;
	private TypeFrame? _inner;
	private RecordFrame? _record;
	private TextPosition _at;
	private int _term;
	private readonly List<IReadOnlyList<TypeTerm>> _alternatives = [];
	private List<TypeTerm> _conjunction = [];
	private TypeTerm? _ready;
	private TypeSyntax? _key;
	private TextPosition _start;
	private string _tag = string.Empty;

	private enum State
	{
		Term,
		AfterTerm,
		ListItem,
		MapKey,
		MapValue,
		TagPayload,
		Done,
	}

	/// <summary>Gets the type that was read.</summary>
	/// <value>Set once the frame has returned.</value>
	public TypeSyntax Syntax { get; private set; } = new([]);

	/// <summary>Gets the evaluations that are in progress inside one another for this type.</summary>
	/// <value>One for each term of the chain and each level inside a term.</value>
	public int Height { get; private set; }

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		if (_state != State.Term)
		{
			_term = Math.Max(_term, (_inner?.Height ?? _record?.Height ?? 0) + 1);
		}

		if (_state == State.ListItem && _inner is not null)
		{
			_ready = new TypeTerm(TermKind.List, _start) { Item = _inner.Syntax };
		}
		else if (_state == State.MapValue && _inner is not null)
		{
			_ready = new TypeTerm(TermKind.Map, _start) { Key = _key, Item = _inner.Syntax };
		}
		else if (_state == State.TagPayload && _inner is not null)
		{
			_ready = new TypeTerm(TermKind.Tag, _start) { Text = _tag, Item = _inner.Syntax };
		}
		else if (_state == State.AfterTerm && _record is not null)
		{
			_ready = new TypeTerm(TermKind.Record, _start) { Fields = _record.Fields };
		}

		bool more = _state switch
		{
			State.ListItem or State.MapValue => CloseAngle(ref parser),
			State.MapKey => ReadMapValue(ref parser),
			State.TagPayload => CloseTag(ref parser),
			_ => true,
		};
		while (more)
		{
			more = _state == State.Term ? ReadTerm(ref parser) : ReadJoin(ref parser);
		}
	}

	private static bool IsScalar(ref Parser parser)
		=> parser.Token.Kind switch
		{
			TokenKind.QuotedString or TokenKind.RawString or TokenKind.MultilineString or TokenKind.Integer or TokenKind.Number
				or TokenKind.Duration or TokenKind.Date or TokenKind.Time or TokenKind.Timestamp or TokenKind.Bytes => true,
			TokenKind.Identifier => IsReservedWord(parser.Raw(parser.Token)),
			_ => false,
		};

	private static bool IsReservedWord(ReadOnlySpan<byte> word)
		=> word.SequenceEqual("null"u8) || word.SequenceEqual("true"u8) || word.SequenceEqual("false"u8);

	private static bool Scalar(ref Parser parser, out LodeNode value)
	{
		if (!IsScalar(ref parser))
		{
			value = new LodeNull();
			return parser.Expected("a literal");
		}

		value = parser.TakeScalar();
		return true;
	}

	// A literal, or a range that starts with one.
	private static bool Literal(ref Parser parser, out TypeTerm term)
	{
		TextPosition at = parser.Token.Start;
		term = new TypeTerm(TermKind.Literal, at);
		if (!Scalar(ref parser, out LodeNode low))
		{
			return false;
		}

		if (!parser.IsOperator(".."u8))
		{
			term = new TypeTerm(TermKind.Literal, at) { Low = low };
			return true;
		}

		parser.Advance();
		if (!Scalar(ref parser, out LodeNode high))
		{
			return false;
		}

		term = new TypeTerm(TermKind.Range, at) { Low = low, High = high };
		return true;
	}

	private static bool Bound(ref Parser parser, out TypeTerm term)
	{
		TextPosition at = parser.Token.Start;
		string symbol = Encoding.ASCII.GetString(parser.Raw(parser.Token));
		parser.Advance();
		bool read = Scalar(ref parser, out LodeNode value);
		term = new TypeTerm(TermKind.Bound, at) { Text = symbol, Low = value };
		return read;
	}

	private static bool IsBound(ref Parser parser)
		=> parser.IsOperator("<="u8) || parser.IsOperator(">="u8) || parser.IsOperator("!="u8) || parser.IsOperator("<"u8)
			|| parser.IsOperator(">"u8);

	private bool Termed()
	{
		_state = State.AfterTerm;
		return true;
	}

	private bool Nest(ref Parser parser, State state)
	{
		_state = state;
		_inner = new TypeFrame(document, operators) { Depth = Depth + 1 };
		parser.Push(_inner);
		return false;
	}

	private bool ReadTerm(ref Parser parser)
	{
		_inner = null;
		_record = null;
		_term = 1;
		_start = parser.Token.Start;
		if (Height == 0)
		{
			_at = parser.Token.Start;
		}

		if (IsScalar(ref parser))
		{
			bool literal = Literal(ref parser, out TypeTerm term);
			_ready = term;
			return literal && Termed();
		}

		if (IsBound(ref parser))
		{
			bool bound = Bound(ref parser, out TypeTerm term);
			_ready = term;
			return bound && Termed();
		}

		if (parser.IsOperator("=~"u8))
		{
			parser.Advance();
			if (parser.Token.Kind != TokenKind.QuotedString)
			{
				return parser.Expected("a string");
			}

			_ready = new TypeTerm(TermKind.Pattern, _start) { Text = parser.Text(parser.Token) };
			parser.Advance();
			return Termed();
		}

		switch (parser.Token.Kind)
		{
			case TokenKind.LeftBrace:
				_state = State.AfterTerm;
				_record = new RecordFrame(document, operators) { Depth = Depth };
				parser.Push(_record);
				return false;
			case TokenKind.At:
				return ReadTagType(ref parser);
			case TokenKind.Identifier:
				return ReadNamedType(ref parser);
			default:
				return parser.Expected("a type");
		}
	}

	private bool ReadNamedType(ref Parser parser)
	{
		ReadOnlySpan<byte> word = parser.Raw(parser.Token);
		bool list = word.SequenceEqual("list"u8);
		bool map = word.SequenceEqual("map"u8);
		bool length = word.SequenceEqual("len"u8);
		TextPosition at = parser.Token.Start;
		if (!parser.CheckName(parser.Token.ByteLength, at))
		{
			return false;
		}

		_ready = new TypeTerm(TermKind.Named, at) { Text = Encoding.UTF8.GetString(word) };
		parser.Advance();
		if (parser.Token.SpaceBefore)
		{
			return Termed();
		}

		if ((list || map) && parser.IsOperator("<"u8))
		{
			if (!parser.CheckDepth(Depth, at))
			{
				return false;
			}

			parser.Advance();
			return Nest(ref parser, list ? State.ListItem : State.MapKey);
		}

		if (length && parser.Token.Kind == TokenKind.LeftParenthesis)
		{
			return parser.CheckDepth(Depth, at) && ReadLength(ref parser);
		}

		return Termed();
	}

	private bool ReadLength(ref Parser parser)
	{
		parser.Advance();
		TypeTerm size;
		if (!(IsBound(ref parser) ? Bound(ref parser, out size) : Literal(ref parser, out size)))
		{
			return false;
		}

		_ready = new TypeTerm(TermKind.Length, _start) { Size = size };

		if (parser.Token.Kind != TokenKind.RightParenthesis)
		{
			return parser.Expected("')'");
		}

		parser.Advance();
		return Termed();
	}

	private bool ReadTagType(ref Parser parser)
	{
		TextPosition at = parser.Token.Start;
		int length = 0;
		StringBuilder name = new();
		do
		{
			parser.Advance();
			if (parser.Token.Kind != TokenKind.Identifier || parser.Token.SpaceBefore)
			{
				return parser.Expected("a tag name");
			}

			length += parser.Token.ByteLength + 1;
			if (!parser.CheckName(length - 1, at))
			{
				return false;
			}

			name.Append(name.Length > 0 ? "." : string.Empty).Append(parser.Text(parser.Token));

			parser.Advance();
		}
		while (parser.Token.Kind == TokenKind.Dot && !parser.Token.SpaceBefore);

		_tag = name.ToString();
		if (parser.Token.Kind != TokenKind.LeftParenthesis || parser.Token.SpaceBefore)
		{
			_ready = new TypeTerm(TermKind.Tag, at) { Text = _tag };
			return Termed();
		}

		if (!parser.CheckDepth(Depth, at))
		{
			return false;
		}

		parser.Advance();
		return Nest(ref parser, State.TagPayload);
	}

	private bool CloseTag(ref Parser parser)
	{
		if (parser.Token.Kind != TokenKind.RightParenthesis)
		{
			return parser.Expected("')'");
		}

		parser.Advance();
		return Termed();
	}

	private bool ReadMapValue(ref Parser parser)
	{
		if (parser.Token.Kind != TokenKind.Comma)
		{
			return parser.Expected("','");
		}

		_term = Math.Max(_term, (_inner?.Height ?? 0) + 1);
		_key = _inner?.Syntax;

		parser.Advance();
		return Nest(ref parser, State.MapValue);
	}

	private bool CloseAngle(ref Parser parser)
	{
		// The lexer reads >= as one token; here it is > and then =.
		if (parser.IsOperator(">="u8))
		{
			parser.DropFirstCharacter();
			return Termed();
		}

		if (!parser.IsOperator(">"u8))
		{
			return parser.Expected("'>'");
		}

		parser.Advance();
		return Termed();
	}

	// The joining operators stand on the line of what precedes them.
	private bool ReadJoin(ref Parser parser)
	{
		// The term that just ended joins the chain.
		Height = Height == 0 ? _term : Math.Max(Height, _term) + 1;
		int limit = parser.Limits.MaxEvaluationDepth;
		if (Height > limit)
		{
			return parser.Fail(DiagnosticCodes.GBLD0028, _at, limit.ToString(CultureInfo.InvariantCulture));
		}

		if (_ready is not null)
		{
			_conjunction.Add(_ready);
			_ready = null;
		}

		if ((parser.IsOperator("&"u8) || parser.IsOperator("|"u8)) && !parser.Token.LineBreakBefore)
		{
			if (parser.IsOperator("|"u8))
			{
				_alternatives.Add(_conjunction);
				_conjunction = [];
			}

			if (!operators.Add(ref parser, parser.Token.Start))
			{
				return false;
			}

			_at = parser.Token.Start;
			parser.Advance();
			_state = State.Term;
			return true;
		}

		_alternatives.Add(_conjunction);
		Syntax = new TypeSyntax(_alternatives);
		_state = State.Done;
		parser.Return(new LodeNull());
		return false;
	}
}
