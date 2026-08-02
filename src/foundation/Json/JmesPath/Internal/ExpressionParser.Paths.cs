// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Paths: dots, indexes and projections.
/// </content>
internal sealed partial class ExpressionParser
{
	/// <summary>
	/// Parses an operand with the dots and brackets that follow it.
	/// </summary>
	private SyntaxNode ParsePath()
	{
		List<SyntaxNode> steps = [];
		if (Accept(TokenKind.Star))
		{
			steps.Add(CurrentNode.Instance);
			steps.Add(new ProjectionNode(ProjectionKind.Values, ParseEach()));
		}
		else if (Current.Kind is TokenKind.Filter or TokenKind.Flatten || StartsBracketSpecifier())
		{
			// The loop below reads the bracket, applied to the current node.
			steps.Add(CurrentNode.Instance);
		}
		else
		{
			steps.Add(ParseOperand());
		}

		return ParseSteps(steps, projected: false);
	}

	/// <summary>
	/// Parses what a projection applies to each item: the rest of the path, up to a flatten, which takes all items at once.
	/// </summary>
	private SyntaxNode ParseEach()
	{
		Enter();
		SyntaxNode each = ParseSteps([CurrentNode.Instance], projected: true);
		_depth--;
		return each;
	}

	private SyntaxNode ParseSteps(List<SyntaxNode> steps, bool projected)
	{
		while (true)
		{
			switch (Current.Kind)
			{
				case TokenKind.Dot:
					_index++;
					steps.Add(Accept(TokenKind.Star) ? new ProjectionNode(ProjectionKind.Values, ParseEach()) : ParseMember());
					break;
				case TokenKind.LeftBracket:
					steps.Add(ParseBracket());
					break;
				case TokenKind.Filter:
					_index++;
					SyntaxNode condition = ParseExpression();
					Expect(TokenKind.RightBracket);
					steps.Add(new ProjectionNode(ProjectionKind.Filter, ParseEach(), Condition: condition));
					break;
				case TokenKind.Flatten when !projected:
					_index++;
					steps.Add(new ProjectionNode(ProjectionKind.Flatten, ParseEach()));
					break;
				default:
					return steps.Count == 1 ? steps[0] : new SequenceNode(steps);
			}
		}
	}

	/// <summary>
	/// Parses what may follow a dot, other than a wildcard.
	/// </summary>
	private SyntaxNode ParseMember()
		=> Current.Kind switch
		{
			TokenKind.Identifier => ParseName(),
			TokenKind.QuotedIdentifier => new FieldNode(_tokens[_index++].Text),
			TokenKind.LeftBracket => ParseMultiSelectList(),
			TokenKind.LeftBrace => ParseMultiSelectHash(),
			_ => throw Unexpected(Current),
		};

	private bool StartsBracketSpecifier()
		=> Current.Kind is TokenKind.LeftBracket
			&& _tokens[_index + 1].Kind switch
			{
				TokenKind.Number or TokenKind.Colon => true,
				TokenKind.Star => _tokens[_index + 2].Kind is TokenKind.RightBracket,
				_ => false,
			};

	/// <summary>
	/// Parses an index, a slice or <c>[*]</c>, from its opening bracket.
	/// </summary>
	private SyntaxNode ParseBracket()
	{
		if (!StartsBracketSpecifier())
		{
			throw Unexpected(_tokens[_index + 1]);
		}

		_index++;
		if (Accept(TokenKind.Star))
		{
			_index++;
			return new ProjectionNode(ProjectionKind.Elements, ParseEach());
		}

		int? start = AcceptInteger();
		if (!Accept(TokenKind.Colon))
		{
			// StartsBracketSpecifier saw a number or a colon, so there is a number here.
			Expect(TokenKind.RightBracket);
			return new IndexNode(start!.Value);
		}

		int? stop = AcceptInteger();
		int? step = Accept(TokenKind.Colon) ? AcceptInteger() : null;
		Expect(TokenKind.RightBracket);
		return new ProjectionNode(ProjectionKind.Slice, ParseEach(), new SliceBounds(start, stop, step));
	}

	/// <summary>
	/// Reads a number if there is one, held within the range whose negation is also an <see cref="int"/>.
	/// </summary>
	private int? AcceptInteger()
	{
		Token token = Current;
		if (!Accept(TokenKind.Number))
		{
			return null;
		}

		// No array or string is long enough to tell a saturated bound from the number as written.
		return long.TryParse(token.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value)
			? (int)Math.Clamp(value, -int.MaxValue, int.MaxValue)
			: token.Text[0] == '-' ? -int.MaxValue : int.MaxValue;
	}
}
