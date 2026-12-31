// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <content>Values and tags.</content>
internal ref partial struct Parser
{
	private void ReadValue()
	{
		switch (_token.Kind)
		{
			case TokenKind.LeftBrace:
				if (CheckDepth(_valueDepth, _token.Start))
				{
					OpenMap(_valueDepth);
				}

				break;
			case TokenKind.LeftBracket:
				if (CheckDepth(_valueDepth, _token.Start))
				{
					Open(new ListFrame { Depth = _valueDepth, Closer = TokenKind.RightBracket });
				}

				break;
			case TokenKind.At:
				ReadTag();
				break;
			case TokenKind.Identifier:
				ReadWordValue();
				break;
			case TokenKind.QuotedString or TokenKind.RawString or TokenKind.MultilineString:
				Scalar(new LodeString(_lexer.GetText(_token)));
				break;
			case TokenKind.Integer:
				Scalar(new LodeInteger(_token.Literal<BigInteger>()));
				break;
			case TokenKind.Number:
				Scalar(new LodeNumber(_token.Literal<string>()));
				break;
			case TokenKind.Duration:
				Scalar(new LodeDuration(_token.Literal<TimeSpan>()));
				break;
			case TokenKind.Date:
				Scalar(new LodeDate(_token.Literal<DateOnly>()));
				break;
			case TokenKind.Time:
				Scalar(new LodeTime(_token.Literal<TimeOnly>()));
				break;
			case TokenKind.Timestamp:
				Scalar(new LodeTimestamp(_token.Literal<DateTimeOffset>()));
				break;
			case TokenKind.Bytes:
				Scalar(new LodeBytes(_token.Literal<byte[]>()));
				break;
			case TokenKind.TemplateString:
				Construct("an interpolated string", _token.Start);
				break;
			case TokenKind.LeftParenthesis:
				if (_options.Profile != LodeProfile.Full || CheckBinaryMinus())
				{
					Construct("an expression", _token.Start);
				}

				break;
			default:
				if (IsOperator("$"u8))
				{
					Construct("a reference", _token.Start);
				}
				else
				{
					Expected("a value");
				}

				break;
		}
	}

	// null, true and false; a longer word that starts with one of them is an error, any other is a reference.
	private void ReadWordValue()
	{
		ReadOnlySpan<byte> word = _lexer.Raw(_token);
		if (word.SequenceEqual("null"u8))
		{
			Scalar(new LodeNull());
		}
		else if (word.SequenceEqual("true"u8) || word.SequenceEqual("false"u8))
		{
			Scalar(new LodeBoolean(word[0] == 't'));
		}
		else if (word.StartsWith("null"u8) || word.StartsWith("true"u8) || word.StartsWith("false"u8))
		{
			Expected("a value");
		}
		else
		{
			Construct("a reference", _token.Start);
		}
	}

	// The current token is the whole value.
	private void Scalar(LodeNode value)
	{
		if (CountNode(_token.Start))
		{
			_value = value;
			Positions?.Values.Add(value, _token.Start);
			Advance();
			_step = Step.Completed;
		}
	}

	private void ReadTag()
	{
		TextPosition start = _token.Start;
		if (!ReadTagName(start, out string name))
		{
			return;
		}

		bool standard = StandardTags.IsStandard(name);
		if (!standard && _options.RejectUnknownTags)
		{
			Fail(DiagnosticCodes.GBLD0305, start, name);
			return;
		}

		bool payload = _token.Kind == TokenKind.LeftParenthesis && !_token.SpaceBefore;
		if (payload)
		{
			if (!CheckDepth(_valueDepth + 1, _token.Start))
			{
				return;
			}

			Advance();
		}

		if (!payload || _token.Kind == TokenKind.RightParenthesis)
		{
			if (standard)
			{
				Fail(DiagnosticCodes.GBLD0303, start, name);
			}
			else if (CountNode(start))
			{
				_value = new LodeTagged(name, null);
				TagPositions?.Add(_value, start);
				Positions?.Values.Add(_value, start);
				if (payload)
				{
					Advance();
				}

				_step = Step.Completed;
			}
		}
		else if (standard && IsString(_token.Kind))
		{
			ReadStandardArgument(name, start);
		}
		else if (standard || CountNode(start))
		{
			_frames.Add(new TagFrame { Depth = _valueDepth + 1, Name = name, Start = start });
			_valueDepth++;
			_step = Step.Value;
		}
	}

	// The name is identifiers joined by dots, all glued to the @.
	private bool ReadTagName(TextPosition start, out string name)
	{
		name = string.Empty;
		StringBuilder? joined = null;
		int length = 0;
		bool more = true;
		while (more)
		{
			Advance();
			if (_token.Kind != TokenKind.Identifier || _token.SpaceBefore)
			{
				return Expected("a tag name");
			}

			length += _token.ByteLength;
			if (!CheckName(length, start))
			{
				return false;
			}

			string part = _lexer.GetText(_token);
			joined?.Append(part);
			name = joined is null ? part : name;
			Advance();
			more = _token.Kind == TokenKind.Dot && !_token.SpaceBefore;
			if (more)
			{
				joined ??= new StringBuilder(name);
				joined.Append('.');
				length++;
			}
		}

		name = joined?.ToString() ?? name;
		return true;
	}

	// A standard tag takes one string, whose length is checked before the string is made.
	private void ReadStandardArgument(string tag, TextPosition start)
	{
		if ((tag is "decimal" or "duration") && _token.ByteLength > _limits.MaxNumberChars)
		{
			Fail(DiagnosticCodes.GBLD0015, _token.Start, DiagnosticFactory.Text(_limits.MaxNumberChars));
			return;
		}

		if (!StandardTags.TryCreate(tag, _lexer.GetText(_token), out LodeNode? value))
		{
			Fail(DiagnosticCodes.GBLD0304, _token.Start, tag);
			return;
		}

		if (!CountNode(start))
		{
			return;
		}

		Advance();
		if (ExpectEndOfPayload())
		{
			_value = value;
			Positions?.Values.Add(value, start);
			Advance();
			_step = Step.Completed;
		}
	}

	private bool ExpectEndOfPayload()
		=> _token.Kind switch
		{
			TokenKind.RightParenthesis => true,
			TokenKind.Comma => Fail(DiagnosticCodes.GBLD0207, _token.Start),
			_ => Expected("')'"),
		};

	// The payload of a tag is complete.
	private void CompleteTag(TagFrame frame)
	{
		if (!ExpectEndOfPayload())
		{
			return;
		}

		_frames.RemoveAt(_frames.Count - 1);
		if (StandardTags.IsStandard(frame.Name))
		{
			// Only a payload that is not a string gets here.
			Fail(DiagnosticCodes.GBLD0303, frame.Start, frame.Name);
			return;
		}

		_value = new LodeTagged(frame.Name, _value);
		TagPositions?.Add(_value, frame.Start);
		Positions?.Values.Add(_value, frame.Start);
		Advance();
		_step = Step.Completed;
	}

	// The one rule of expressions checked so far: a binary minus has space on each side.
	private bool CheckBinaryMinus()
	{
		Stack<TokenKind> open = new();
		Token token = _token;
		do
		{
			if (token.Kind is TokenKind.LeftParenthesis or TokenKind.LeftBracket or TokenKind.LeftBrace)
			{
				if (open.Count == _limits.MaxDepth)
				{
					return true;
				}

				open.Push(token.Kind);
			}
			else if (IsCloser(token.Kind))
			{
				open.Pop();
			}

			Token next = _lexer.Next();
			bool separated = next.LineBreakBefore && open.TryPeek(out TokenKind inner) && inner != TokenKind.LeftParenthesis;
			if (IsOperand(token.Kind) && !separated)
			{
				ReadOnlySpan<byte> raw = _lexer.Raw(next);
				bool signed = (next.Kind is TokenKind.Integer or TokenKind.Number or TokenKind.Duration) && raw[0] == '-';
				if (signed)
				{
					return Fail(DiagnosticCodes.GBLD0208, next.Start);
				}

				if (next.Kind == TokenKind.Operator && raw.SequenceEqual("-"u8))
				{
					Token after = _lexer.Next();
					if (after.Kind != TokenKind.Error && !(next.SpaceBefore && after.SpaceBefore))
					{
						return Fail(DiagnosticCodes.GBLD0208, next.Start);
					}

					// The minus is neither an operand nor a bracket, so the scan goes on after it.
					next = after;
				}
			}

			token = next;
		}
		while (open.Count > 0 && token.Kind is not (TokenKind.EndOfInput or TokenKind.Error));

		// The lexer reported the error.
		if (token.Kind == TokenKind.Error)
		{
			_step = Step.Stopped;
			return false;
		}

		return true;
	}

	private static bool IsOperand(TokenKind kind)
		=> kind is TokenKind.Identifier or TokenKind.Integer or TokenKind.Number or TokenKind.Duration or TokenKind.Date
			or TokenKind.Time or TokenKind.Timestamp or TokenKind.Bytes or TokenKind.QuotedString
			or TokenKind.RightParenthesis or TokenKind.RightBracket or TokenKind.RightBrace;
}
