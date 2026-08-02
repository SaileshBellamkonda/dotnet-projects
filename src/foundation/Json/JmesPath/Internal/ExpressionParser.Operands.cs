// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Operands: names, calls, literals, multiselects, parentheses and <c>let</c>.
/// </content>
internal sealed partial class ExpressionParser
{
	private SyntaxNode ParseOperand()
	{
		Token token = Current;
		switch (token.Kind)
		{
			case TokenKind.Identifier:
				return token.Text == "let" && _tokens[_index + 1].Kind is TokenKind.Variable ? ParseLet() : ParseName();
			case TokenKind.LeftBracket:
				return ParseMultiSelectList();
			case TokenKind.LeftBrace:
				return ParseMultiSelectHash();
			case TokenKind.LeftParen:
				_index++;
				SyntaxNode enclosed = ParseExpression();
				Expect(TokenKind.RightParen);
				return enclosed;
		}

		SyntaxNode node = token.Kind switch
		{
			TokenKind.QuotedIdentifier => new FieldNode(token.Text),
			TokenKind.RawString => new StringNode(token.Text),
			TokenKind.Literal => new LiteralNode(ParseLiteral(token)),
			TokenKind.Variable => new VariableNode(token.Text),
			TokenKind.Root => new RootNode(),
			TokenKind.Current => CurrentNode.Instance,
			_ => throw Unexpected(token),
		};
		_index++;
		return node;
	}

	/// <summary>
	/// Parses an unquoted identifier: a property, or a call when a parenthesis follows.
	/// </summary>
	private SyntaxNode ParseName()
	{
		Token name = _tokens[_index++];
		return Accept(TokenKind.LeftParen) ? ParseCall(name) : new FieldNode(name.Text);
	}

	/// <summary>
	/// Parses the arguments of a call and checks the function and the number of arguments.
	/// </summary>
	private FunctionNode ParseCall(Token name)
	{
		if (!_functions.TryGetValue(name.Text, out FunctionSignature? function))
		{
			throw JmesPathErrors.UnknownFunction(name.Text, name.Position);
		}

		List<SyntaxNode> arguments = [];
		if (!Accept(TokenKind.RightParen))
		{
			do
			{
				arguments.Add(Accept(TokenKind.Ampersand) ? new ExpressionReferenceNode(ParseExpression()) : ParseExpression());
			}
			while (Accept(TokenKind.Comma));

			Expect(TokenKind.RightParen);
		}

		return arguments.Count >= function.MinArguments && arguments.Count <= function.MaxArguments
			? new(function, arguments)
			: throw JmesPathErrors.InvalidArity($"The function '{name.Text}' does not take this number of arguments.", name.Position);
	}

	private MultiSelectListNode ParseMultiSelectList()
	{
		_index++;
		List<SyntaxNode> items = [];
		do
		{
			items.Add(ParseExpression());
		}
		while (Accept(TokenKind.Comma));

		Expect(TokenKind.RightBracket);
		return new(items);
	}

	private MultiSelectHashNode ParseMultiSelectHash()
	{
		_index++;
		List<HashEntry> entries = [];
		do
		{
			Token key = Current;
			if (key.Kind is not (TokenKind.Identifier or TokenKind.QuotedIdentifier))
			{
				throw Unexpected(key);
			}

			_index++;
			Expect(TokenKind.Colon);
			entries.Add(new(key.Text, ParseExpression()));
		}
		while (Accept(TokenKind.Comma));

		Expect(TokenKind.RightBrace);
		return new(entries);
	}

	/// <summary>
	/// Parses <c>let $a = b, ... in c</c>. Neither <c>let</c> nor <c>in</c> is reserved: both are also property names.
	/// </summary>
	private LetNode ParseLet()
	{
		_index++;
		List<LetBinding> bindings = [];
		do
		{
			Token variable = Expect(TokenKind.Variable);
			Expect(TokenKind.Assign);
			bindings.Add(new(variable.Text, ParseExpression()));
		}
		while (Accept(TokenKind.Comma));

		if (Current is not { Kind: TokenKind.Identifier, Text: "in" })
		{
			throw Unexpected(Current);
		}

		_index++;
		return new(bindings, ParseExpression());
	}

	/// <summary>
	/// Reads the JSON value of a literal, as strictly as a document is read.
	/// </summary>
	private JsonElement ParseLiteral(Token token)
	{
		byte[] json = Encoding.UTF8.GetBytes(token.Text);
		try
		{
			// The reader walks any depth without recursing, so the depth is checked before an element is built.
			Utf8JsonReader reader = new(json, new JsonReaderOptions { MaxDepth = int.MaxValue });
			while (reader.Read())
			{
				if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray
					&& reader.CurrentDepth >= _options.MaxDocumentDepth)
				{
					throw JmesPathErrors.Limit("A literal is nested deeper than a document may be.");
				}

				if (reader.ValueIsEscaped)
				{
					// Throws for an escaped surrogate without its pair, which would otherwise fail during an evaluation.
					_ = reader.GetString();
				}
			}

			return JsonElement.Parse(json, new JsonDocumentOptions { MaxDepth = _options.MaxDocumentDepth });
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			throw JmesPathErrors.Syntax("The literal is not a JSON value.", token.Position, exception);
		}
	}
}
