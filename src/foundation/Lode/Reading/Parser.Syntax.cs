// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <content>What the syntax of the full profile asks of the parser.</content>
internal ref partial struct Parser
{
	/// <summary>Gets the current token.</summary>
	/// <value>The token that is not yet taken.</value>
	public readonly Token Token => _token;

	/// <summary>Gets the number of values made so far.</summary>
	/// <value>The count that <see cref="LodeLimits.MaxNodes"/> bounds.</value>
	public readonly int Nodes => _nodes;

	/// <summary>Gets the limits of the read.</summary>
	/// <value>The limits.</value>
	public readonly LodeLimits Limits => _limits;

	/// <summary>Gets the level of the value that is read.</summary>
	/// <value>The root is level 1.</value>
	public readonly int ValueDepth => _valueDepth;

	/// <summary>Gets the value that was completed last.</summary>
	/// <value>What a frame asked for.</value>
	public readonly LodeNode Value => _value;

	/// <summary>Gets the innermost open map.</summary>
	/// <value>Valid while the innermost frame is a map.</value>
	public readonly MapFrame CurrentMap => (MapFrame)_frames[^1];

	/// <summary>Gets the token after the current one, without taking the current one.</summary>
	/// <returns>The token.</returns>
	public Token Peek()
	{
		Token next = _ahead ?? _lexer.Next();
		_ahead = next;
		return next;
	}

	/// <summary>Reads the current directive token as the remainder operator, where an operator can stand.</summary>
	/// <remarks>
	/// <para>
	/// The lexer takes <c>%</c> before a letter for a directive. No token after it may have been read.
	/// </para>
	/// </remarks>
	public void SplitRemainder()
		=> _token = _lexer.SplitRemainder(_token);

	/// <summary>Drops the first character of the current token, which is taken on its own.</summary>
	/// <remarks>
	/// <para>
	/// For a token of two operators on one line.
	/// </para>
	/// </remarks>
	public void DropFirstCharacter()
		=> _token = _token with { Start = new TextPosition(_token.Start.Line, _token.Start.Column + 1, _token.Start.Offset + 1), SpaceBefore = false };

	/// <summary>Gets the bytes of a token.</summary>
	/// <param name="token">The token.</param>
	/// <returns>The bytes.</returns>
	public readonly ReadOnlySpan<byte> Raw(Token token)
		=> _lexer.Raw(token);

	/// <summary>Makes the text of an identifier or string.</summary>
	/// <param name="token">The token.</param>
	/// <returns>The text.</returns>
	public readonly string Text(Token token)
		=> _lexer.GetText(token);

	/// <summary>Takes the current token, which is a whole literal, without disturbing the frame that runs.</summary>
	/// <returns>The value of the literal.</returns>
	public LodeNode TakeScalar()
	{
		Step step = _step;
		ReadValue();
		if (_step != Step.Stopped)
		{
			_step = step;
		}

		return _value;
	}

	/// <summary>Gets the text between two byte offsets of the document.</summary>
	/// <param name="start">The first byte.</param>
	/// <param name="end">The byte after the last one.</param>
	/// <returns>The text.</returns>
	public readonly string Between(int start, int end)
		=> Encoding.UTF8.GetString(_lexer.Input[start..end]);

	/// <summary>Opens a frame, which runs next.</summary>
	/// <param name="frame">The frame.</param>
	public void Push(SyntaxFrame frame)
	{
		_frames.Add(frame);
		_step = Step.Syntax;
	}

	/// <summary>Asks for a value at the current token.</summary>
	/// <param name="depth">The level of the value.</param>
	public void ReadValueAt(int depth)
	{
		_valueDepth = depth;
		_step = Step.Value;
	}

	/// <summary>Closes the innermost frame and gives its value to what is around it.</summary>
	/// <param name="value">The value of the frame.</param>
	public void Return(LodeNode value)
	{
		_frames.RemoveAt(_frames.Count - 1);
		Give(value);
	}

	/// <summary>Takes a value that was read without a frame.</summary>
	/// <param name="value">The value.</param>
	public void Give(LodeNode value)
	{
		_value = value;
		_step = Step.Completed;
	}

	/// <summary>Reads a part of an interpolated string.</summary>
	/// <param name="start">Where the string starts.</param>
	/// <param name="bytes">The length of the text so far.</param>
	/// <param name="text">The text of the part.</param>
	/// <param name="interpolation">Whether an interpolation follows.</param>
	/// <returns><see langword="false"/> after an error, which stops the parser.</returns>
	public bool ReadTemplatePart(TextPosition start, ref int bytes, out string text, out bool interpolation)
	{
		if (_lexer.ReadTemplatePart(start, ref bytes, out text, out interpolation))
		{
			return true;
		}

		_step = Step.Stopped;
		return false;
	}
}
