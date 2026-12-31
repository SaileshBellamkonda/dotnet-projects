// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Parsing;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Reads the constructs of the full profile into the tree that the data parser builds.
/// </summary>
/// <remarks>
/// <para>
/// A part that needs evaluation stands in the tree where its value will stand. A document without one is the same tree
/// as that of the data profile.
/// </para>
/// </remarks>
internal sealed class DocumentParser : FullProfileSyntax
{
	private static readonly HashSet<string> _builtInTypes = new(StringComparer.Ordinal)
	{
		"any", "bool", "int", "number", "float", "string", "bytes", "datetime", "date", "time", "duration", "uuid", "ip", "uri",
	};

	/// <summary>Gets a value indicating whether the document has a part that needs evaluation.</summary>
	/// <value>Set by the read.</value>
	public bool HasDeferred { get; private set; }

	/// <inheritdoc/>
	public override bool Accept(ref Parser parser, LodeDeferred part)
	{
		HasDeferred = true;
		int limit = parser.Limits.MaxEvaluationDepth;
		return part.Height <= limit || parser.Fail(DiagnosticCodes.GBLD0028, part.At, limit.ToString(CultureInfo.InvariantCulture));
	}

	/// <inheritdoc/>
	public override void ReadDeclaration(ref Parser parser, string keyword, TextPosition start)
	{
		if (keyword == "import")
		{
			ReadImport(ref parser, start);
			return;
		}

		Token name = parser.Token;
		MapFrame map = parser.CurrentMap;
		if (name.LineBreakBefore)
		{
			parser.Expected("a name");
			return;
		}

		if (!parser.CheckName(name.ByteLength, name.Start))
		{
			return;
		}

		string text = parser.Text(name);
		// A removed entry declares nothing, so not even a built-in name is taken.
		bool declared = keyword == "let" ? map.Declare(text) : map.Discard || (!_builtInTypes.Contains(text) && map.DeclareType(text));
		if (!declared)
		{
			parser.Fail(DiagnosticCodes.GBLD0414, name.Start, text);
			return;
		}

		parser.Advance();
		if (parser.Token.Kind != TokenKind.Colon)
		{
			parser.Expected("':'");
			return;
		}

		parser.Advance();
		parser.Push(keyword == "let"
			? new LetFrame(this, text, start) { Depth = map.Depth + 1 }
			: new TypeDeclarationFrame(this, text, start, name.Start) { Depth = map.Depth + 1 });
	}

	/// <inheritdoc/>
	public override void ReadSpread(ref Parser parser, int depth)
	{
		TextPosition dots = parser.Token.Start;
		if (!parser.IsOperator("..."u8))
		{
			return;
		}

		parser.Advance();
		Token next = parser.Token;
		if (next.Kind == TokenKind.LeftParenthesis)
		{
			parser.Push(new SpreadFrame(this, dots) { Depth = depth });
		}
		else if (IsReference(ref parser))
		{
			if (ReadReference(ref parser, depth, out LodeNode? reference))
			{
				SpreadNode spread = new(dots, reference);
				if (Accept(ref parser, spread))
				{
					parser.Give(spread);
				}
			}
		}
		else if (next.Kind is TokenKind.EndOfInput or TokenKind.Error)
		{
			parser.Expected("a reference or '('");
		}
		else
		{
			parser.Fail(DiagnosticCodes.GBLD0409, dots, KindName(ref parser));
		}
	}

	/// <inheritdoc/>
	public override void ReadValue(ref Parser parser)
	{
		int depth = parser.ValueDepth;
		if (parser.Token.Kind == TokenKind.LeftParenthesis)
		{
			parser.Push(new GroupFrame(this, new OperatorCount()) { Depth = depth });
		}
		else if (parser.Token.Kind == TokenKind.TemplateString)
		{
			parser.Push(new TemplateFrame(this, new OperatorCount()) { Depth = depth });
		}
		else if (ReadReference(ref parser, depth, out LodeNode? reference))
		{
			if (reference is LodeDeferred part)
			{
				part.ExpressionStart = part.At;
			}

			parser.Give(reference);
		}
	}

	/// <inheritdoc/>
	public override void ReadPayload(ref Parser parser)
		=> parser.Push(new ExpressionParser(this, new OperatorCount()) { Depth = parser.ValueDepth });

	private static bool IsReference(ref Parser parser)
	{
		if (parser.IsOperator("$"u8))
		{
			return true;
		}

		ReadOnlySpan<byte> word = parser.Token.Kind == TokenKind.Identifier ? parser.Raw(parser.Token) : default;
		return !word.IsEmpty && !word.SequenceEqual("null"u8) && !word.SequenceEqual("true"u8) && !word.SequenceEqual("false"u8);
	}

	private static string KindName(ref Parser parser)
		=> parser.Token.Kind switch
		{
			TokenKind.LeftBrace => "Map",
			TokenKind.LeftBracket => "List",
			TokenKind.At => "Tagged",
			TokenKind.Identifier => parser.Raw(parser.Token).SequenceEqual("null"u8) ? "Null" : "Boolean",
			TokenKind.QuotedString or TokenKind.RawString or TokenKind.MultilineString or TokenKind.TemplateString => "String",
			_ => parser.Token.Kind.ToString(),
		};

	// A reference in place of a value: steps are glued, and an index is a literal.
	private bool ReadReference(ref Parser parser, int depth, [NotNullWhen(true)] out LodeNode? reference)
	{
		reference = null;
		OperatorCount operators = new();
		Token first = parser.Token;
		string name = first.Kind == TokenKind.Identifier ? parser.Text(first) : "$";
		ReferenceNode root = new(first.Start, name);
		if (!Accept(ref parser, root))
		{
			return false;
		}

		parser.Advance();
		LodeNode target = root;
		while (!parser.Token.SpaceBefore && parser.Token.Kind is TokenKind.Dot or TokenKind.LeftBracket)
		{
			Token step = parser.Token;
			if (!operators.Add(ref parser, step.Start))
			{
				return false;
			}

			LodeDeferred? next = step.Kind == TokenKind.Dot ? ReadMember(ref parser, target) : ReadLiteralIndex(ref parser, target, depth);
			if (next is null || !Accept(ref parser, next))
			{
				return false;
			}

			target = next;
		}

		reference = target;
		return true;
	}

	private static MemberNode? ReadMember(ref Parser parser, LodeNode target)
	{
		TextPosition dot = parser.Token.Start;
		parser.Advance();
		if (parser.Token.Kind != TokenKind.Identifier || parser.Token.SpaceBefore)
		{
			parser.Expected("a member name");
			return null;
		}

		MemberNode member = new(dot, target, parser.Text(parser.Token));
		parser.Advance();
		return member;
	}

	private static IndexNode? ReadLiteralIndex(ref Parser parser, LodeNode target, int depth)
	{
		TextPosition bracket = parser.Token.Start;
		if (!parser.CheckDepth(depth, bracket))
		{
			return null;
		}

		parser.Advance();
		Token index = parser.Token;
		LodeNode value;
		if (index.Kind == TokenKind.Integer)
		{
			value = new LodeInteger(index.Literal<BigInteger>());
		}
		else if (index.Kind == TokenKind.QuotedString)
		{
			value = new LodeString(parser.Text(index));
		}
		else
		{
			parser.Expected("an integer or a string");
			return null;
		}

		parser.Advance();
		if (parser.Token.Kind != TokenKind.RightBracket)
		{
			parser.Expected("']'");
			return null;
		}

		parser.Advance();
		return new IndexNode(bracket, target, value);
	}

	private void ReadImport(ref Parser parser, TextPosition start)
	{
		Token reference = parser.Token;
		MapFrame map = parser.CurrentMap;
		string text = parser.Text(reference);
		parser.Advance();
		if (reference.LineBreakBefore)
		{
			parser.Fail(DiagnosticCodes.GBLD0201, reference.Start, "a string on the same line");
			return;
		}

		if (!reference.SpaceBefore)
		{
			parser.Fail(DiagnosticCodes.GBLD0201, reference.Start, "a space");
			return;
		}

		if (parser.Token.LineBreakBefore)
		{
			parser.Expected("'as'");
			return;
		}

		if (!parser.Token.SpaceBefore)
		{
			parser.Expected("a space");
			return;
		}

		parser.Advance();
		Token alias = parser.Token;
		if (alias.Kind != TokenKind.Identifier || alias.LineBreakBefore)
		{
			parser.Expected("a name");
			return;
		}

		if (!parser.CheckName(alias.ByteLength, alias.Start))
		{
			return;
		}

		string name = parser.Text(alias);
		if (!map.Declare(name))
		{
			parser.Fail(DiagnosticCodes.GBLD0414, alias.Start, name);
			return;
		}

		parser.Advance();
		ImportNode import = new(start, text, reference.Start, name);
		if (Accept(ref parser, import))
		{
			parser.Give(import);
		}
	}
}
