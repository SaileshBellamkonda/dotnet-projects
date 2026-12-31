// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Reads the data of one document from its tokens.
/// </summary>
/// <remarks>
/// <para>
/// The open maps, lists and tags are in a list, not on the call stack. The limits are checked before the value that
/// breaches them is made, and nothing is read after the first error.
/// </para>
/// </remarks>
[SuppressMessage("Style", "IDE0032:Use auto property", Justification = "Auto properties would declare instance fields of this partial struct in a second file (CS0282).")]
internal ref partial struct Parser
{
	private readonly LodeReaderOptions _options;
	private readonly LodeLimits _limits;
	private readonly DiagnosticBag _diagnostics;
	private readonly List<Frame> _frames = [];
	private readonly FullProfileSyntax? _syntax;
	private Lexer _lexer;
	private Token _token;
	private Token? _ahead;
	// Where the root starts, to read it again as a value when it is no entry.
	private Lexer _rootLexer;
	private Token _rootToken;
	// Set before the loop reaches a completed value.
	private LodeNode _value = new LodeNull();
	private Step _step;
	private int _valueDepth;
	private int _nodes;
	private bool _dataDirective;

	/// <summary>Gets the most values that the document may hold, when fewer than the limit.</summary>
	/// <value><see langword="null"/> for the limit alone.</value>
	public int? NodeBudget { get; init; }

	/// <summary>Initializes a parser of a document.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="options">The options.</param>
	/// <param name="limits">The limits of the read.</param>
	/// <param name="diagnostics">Receives errors and warnings.</param>
	/// <param name="syntax">Reads the constructs of the full profile, or <see langword="null"/> when nothing does.</param>
	public Parser(ReadOnlySpan<byte> utf8, LodeReaderOptions options, LodeLimits limits, DiagnosticBag diagnostics, FullProfileSyntax? syntax = null)
	{
		_syntax = syntax;
		_options = options;
		_limits = limits;
		_diagnostics = diagnostics;
		_lexer = new Lexer(utf8, limits, diagnostics) { SplitTemplates = syntax is not null };
	}

	// What the loop does with the current token.
	private enum Step
	{
		Entry,
		Element,
		Value,
		Syntax,
		Completed,
		Stopped,
	}

	/// <summary>Gets where each tagged value stands, by reference.</summary>
	/// <value><see langword="null"/> when the positions are not wanted.</value>
	public Dictionary<LodeNode, TextPosition>? TagPositions { get; init; }

	/// <summary>Gets where each value and key stands.</summary>
	/// <value><see langword="null"/> when the positions are not wanted.</value>
	public SourcePositions? Positions { get; init; }

	/// <summary>Gets the version of the document.</summary>
	/// <value>1.0 without a version directive.</value>
	public Version Version { get; private set; } = new(1, 0);

	/// <summary>Gets the profile the document says it was written for.</summary>
	/// <value>The data profile without a profile directive.</value>
	public LodeProfile Profile { get; private set; }

	/// <summary>Gets the schema the document names.</summary>
	/// <value>The reference, or <see langword="null"/>.</value>
	public string? SchemaReference { get; private set; }

	/// <summary>Gets the pin of that schema.</summary>
	/// <value>The hexadecimal digits, or <see langword="null"/>.</value>
	public string? SchemaPin { get; private set; }

	/// <summary>Gets where the reference of <c>%schema</c> stands.</summary>
	/// <value>Its first character, when there is one.</value>
	public TextPosition SchemaReferenceAt { get; private set; }

	/// <summary>Reads the document.</summary>
	/// <returns>The data, or <see langword="null"/> after an error.</returns>
	public LodeNode? Parse()
	{
		Advance();
		if (ReadDirectives())
		{
			StartRoot();
			Run();
		}

		return _diagnostics.HasErrors ? null : _value;
	}

	private void Run()
	{
		while (_step != Step.Stopped)
		{
			switch (_step)
			{
				case Step.Entry:
					ReadEntry();
					break;
				case Step.Element:
					ReadElement();
					break;
				case Step.Value:
					ReadValue();
					break;
				case Step.Syntax:
					((SyntaxFrame)_frames[^1]).Run(ref this);
					break;
				default:
					Complete();
					break;
			}
		}
	}

	private void StartRoot()
	{
		_rootLexer = _lexer;
		_rootToken = _token;
		if (_token.Kind == TokenKind.Error)
		{
			_step = Step.Stopped;
		}
		else if (_token.Kind == TokenKind.EndOfInput || RootIsEntries())
		{
			_nodes = 1;
			MapFrame root = new() { Depth = 1, Closer = TokenKind.EndOfInput, Start = _token.Kind == TokenKind.EndOfInput ? new TextPosition(1, 1, 0) : _token.Start };
			_frames.Add(root);
			StartContent(root);
		}
		else
		{
			_valueDepth = 1;
			_step = Step.Value;
		}
	}

	// The token after the first one tells an entry from a single value.
	private bool RootIsEntries()
	{
		if ((_token.Kind is TokenKind.Removal or TokenKind.Semicolon) || IsOperator("..."u8))
		{
			return true;
		}

		bool word = _token.Kind == TokenKind.Identifier;
		if (!word && !IsString(_token.Kind))
		{
			return false;
		}

		Token next = _lexer.Next();
		_ahead = next;
		if ((next.Kind is TokenKind.Colon or TokenKind.LeftBrace or TokenKind.Dot) || IsString(next.Kind))
		{
			return true;
		}

		if (!word || next.Kind == TokenKind.EndOfInput || IsReservedWord(_lexer.Raw(_token)))
		{
			return false;
		}

		return next.SpaceBefore || next.Kind is not (TokenKind.LeftParenthesis or TokenKind.LeftBracket);
	}

	public void Advance()
	{
		_token = _ahead ?? _lexer.Next();
		_ahead = null;
	}

	private static bool IsString(TokenKind kind)
		=> kind is TokenKind.QuotedString or TokenKind.RawString or TokenKind.MultilineString;

	private static bool IsCloser(TokenKind kind)
		=> kind is TokenKind.RightBrace or TokenKind.RightBracket or TokenKind.RightParenthesis;

	private static bool IsReservedWord(ReadOnlySpan<byte> word)
		=> word.SequenceEqual("null"u8) || word.SequenceEqual("true"u8) || word.SequenceEqual("false"u8);

	public readonly bool IsOperator(ReadOnlySpan<byte> text)
		=> _token.Kind == TokenKind.Operator && _lexer.Raw(_token).SequenceEqual(text);

	// Adds the first error, unless the lexer reported one, and stops the loop.
	public bool Fail(string code, TextPosition at, params ReadOnlySpan<string> values)
	{
		if (!_diagnostics.HasErrors)
		{
			_diagnostics.Add(_lexer.Report(code, at, values));
		}

		_step = Step.Stopped;
		return false;
	}

	// The current token cannot stand here; the end of the input has its own code.
	public bool Expected(string expected)
	{
		if (_token.Kind == TokenKind.Directive)
		{
			return Fail(DiagnosticCodes.GBLD0222, _token.Start);
		}

		return Fail(_token.Kind == TokenKind.EndOfInput ? DiagnosticCodes.GBLD0202 : DiagnosticCodes.GBLD0201, _token.Start, expected);
	}

	// The constructs of the full profile are read for a full document by a reader that was given their syntax.
	private readonly bool ReadsFullSyntax([NotNullWhen(true)] out FullProfileSyntax? syntax)
	{
		syntax = _options.Profile == LodeProfile.Full && !_dataDirective ? _syntax : null;
		return syntax is not null;
	}

	private bool Refuse(string construct, TextPosition at)
		=> Fail(DiagnosticCodes.GBLD0301, at, construct);

	public bool CountNode(TextPosition at)
		=> ++_nodes <= (NodeBudget ?? _limits.MaxNodes) || Fail(DiagnosticCodes.GBLD0012, at, DiagnosticFactory.Text(_limits.MaxNodes));

	public bool CheckDepth(int depth, TextPosition at)
		=> depth <= _limits.MaxDepth || Fail(DiagnosticCodes.GBLD0011, at, DiagnosticFactory.Text(_limits.MaxDepth));

	public bool CheckName(int length, TextPosition at)
		=> length <= _limits.MaxKeyBytes || Fail(DiagnosticCodes.GBLD0014, at, DiagnosticFactory.Text(_limits.MaxKeyBytes));
}
