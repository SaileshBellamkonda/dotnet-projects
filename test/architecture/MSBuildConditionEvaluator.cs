// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Decides whether a centrally injected MSBuild item applies to a given project, by evaluating the small subset of
/// MSBuild <c>Condition</c> syntax the shared build files use to target projects by name.
/// </summary>
/// <remarks>
/// <para>
/// The shared build files inject items per project name, for example <c>Core.Cli</c> only for
/// <c>$(MSBuildProjectName.StartsWith('Apps.Cli.'))</c>. Treating every injection as universal would blame
/// <c>Core.NetTiller</c> for references it never receives, so this evaluator understands <c>$(MSBuildProjectName)</c>
/// comparisons and its <c>StartsWith</c>, <c>EndsWith</c> and <c>Contains</c> methods, the <c>==</c> and <c>!=</c>
/// operators, <c>!</c>, <c>And</c>, <c>Or</c> and parentheses.
/// </para>
/// <para>
/// Everything else (other properties such as <c>$(IsPackable)</c>, <c>Exists(...)</c>, syntax it cannot parse) evaluates to
/// "unknown", and unknown means the item applies. The evaluator therefore errs toward reporting a reference that may not
/// really be injected, never toward hiding one that is. Logic is three-valued (Kleene), so an unknown operand does not
/// mask a definite one: <c>false And unknown</c> is false and <c>true Or unknown</c> is true.
/// </para>
/// </remarks>
internal static class MSBuildConditionEvaluator
{
	private const string ProjectNameProperty = "MSBuildProjectName";

	/// <summary>
	/// Determines whether an item guarded by <paramref name="condition"/> is injected into <paramref name="projectName"/>.
	/// </summary>
	/// <param name="condition">The MSBuild condition, or <see langword="null"/> for an unconditional item.</param>
	/// <param name="projectName">The project name, which is what <c>$(MSBuildProjectName)</c> evaluates to.</param>
	/// <returns><see langword="false"/> only when the condition definitely does not hold for the project.</returns>
	public static bool AppliesTo(string? condition, string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		if (string.IsNullOrWhiteSpace(condition))
		{
			return true;
		}

		try
		{
			ConditionParser parser = new(Tokenize(condition), projectName);
			return parser.Evaluate() ?? true;
		}
		catch (FormatException)
		{
			return true;
		}
	}

	private static List<Token> Tokenize(string condition)
	{
		List<Token> tokens = [];
		int position = 0;

		while (position < condition.Length)
		{
			char current = condition[position];

			if (char.IsWhiteSpace(current))
			{
				position++;
			}
			else if (current == '$' && position + 1 < condition.Length && condition[position + 1] == '(')
			{
				int end = ClosingParenthesis(condition, position + 1);
				tokens.Add(PropertyToken(condition.Substring(position + 2, end - position - 2)));
				position = end + 1;
			}
			else if (current == '\'')
			{
				int end = condition.IndexOf('\'', position + 1);
				if (end < 0)
				{
					throw new FormatException("Unterminated string literal.");
				}

				tokens.Add(new Token(TokenKind.Text, condition.Substring(position + 1, end - position - 1)));
				position = end + 1;
			}
			else if (condition.AsSpan(position).StartsWith("==", StringComparison.Ordinal))
			{
				tokens.Add(new Token(TokenKind.Equal, "=="));
				position += 2;
			}
			else if (condition.AsSpan(position).StartsWith("!=", StringComparison.Ordinal))
			{
				tokens.Add(new Token(TokenKind.NotEqual, "!="));
				position += 2;
			}
			else if (current is '!' or '(' or ')')
			{
				tokens.Add(new Token(current switch { '!' => TokenKind.Not, '(' => TokenKind.Open, _ => TokenKind.Close }, current.ToString()));
				position++;
			}
			else if (char.IsLetter(current))
			{
				int end = position;
				while (end < condition.Length && char.IsLetter(condition[end]))
				{
					end++;
				}

				string word = condition[position..end];
				if (string.Equals(word, "And", StringComparison.OrdinalIgnoreCase))
				{
					tokens.Add(new Token(TokenKind.And, word));
				}
				else if (string.Equals(word, "Or", StringComparison.OrdinalIgnoreCase))
				{
					tokens.Add(new Token(TokenKind.Or, word));
				}
				else if (end < condition.Length && condition[end] == '(')
				{
					// A function call such as Exists('...'): not modelled, so unknown.
					end = ClosingParenthesis(condition, end);
					tokens.Add(new Token(TokenKind.Unknown, condition[position..(end + 1)]));
					end++;
				}
				else
				{
					throw new FormatException($"Unexpected word '{word}'.");
				}

				position = end;
			}
			else
			{
				throw new FormatException($"Unexpected character '{current}'.");
			}
		}

		return tokens;
	}

	private static int ClosingParenthesis(string text, int openIndex)
	{
		int depth = 0;
		for (int index = openIndex; index < text.Length; index++)
		{
			if (text[index] == '(')
			{
				depth++;
			}
			else if (text[index] == ')' && --depth == 0)
			{
				return index;
			}
		}

		throw new FormatException("Unbalanced parenthesis.");
	}

	private static Token PropertyToken(string body)
	{
		if (string.Equals(body, ProjectNameProperty, StringComparison.OrdinalIgnoreCase))
		{
			return new Token(TokenKind.ProjectName, body);
		}

		int dot = body.IndexOf('.', StringComparison.Ordinal);
		if (dot > 0 && string.Equals(body[..dot], ProjectNameProperty, StringComparison.OrdinalIgnoreCase))
		{
			string call = body[(dot + 1)..];
			foreach (string method in (string[])["StartsWith", "EndsWith", "Contains"])
			{
				string prefix = method + "('";
				if (call.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && call.EndsWith("')", StringComparison.Ordinal))
				{
					return new Token(TokenKind.ProjectNameMethod, method, call[prefix.Length..^2]);
				}
			}
		}

		return new Token(TokenKind.Unknown, body);
	}

	private enum TokenKind
	{
		Text,
		ProjectName,
		ProjectNameMethod,
		Unknown,
		Equal,
		NotEqual,
		Not,
		And,
		Or,
		Open,
		Close,
	}

	private readonly record struct Token(TokenKind Kind, string Value, string? Argument = null);

	private sealed class ConditionParser(List<Token> tokens, string projectName)
	{
		private int _position;

		public bool? Evaluate()
		{
			bool? result = ParseOr();
			if (_position != tokens.Count)
			{
				throw new FormatException("Unexpected trailing tokens.");
			}

			return result;
		}

		private bool? ParseOr()
		{
			bool? left = ParseAnd();
			while (Accept(TokenKind.Or))
			{
				bool? right = ParseAnd();
				left = left == true || right == true ? true : left == false && right == false ? false : null;
			}

			return left;
		}

		private bool? ParseAnd()
		{
			bool? left = ParseUnary();
			while (Accept(TokenKind.And))
			{
				bool? right = ParseUnary();
				left = left == false || right == false ? false : left == true && right == true ? true : null;
			}

			return left;
		}

		private bool? ParseUnary() => Accept(TokenKind.Not) ? !ParseUnary() : ParsePrimary();

		private bool? ParsePrimary()
		{
			if (Accept(TokenKind.Open))
			{
				bool? inner = ParseOr();
				return Accept(TokenKind.Close) ? inner : throw new FormatException("Missing closing parenthesis.");
			}

			Token token = Next();

			switch (token.Kind)
			{
				case TokenKind.ProjectNameMethod:
					return token.Value switch
					{
						"StartsWith" => projectName.StartsWith(token.Argument!, StringComparison.OrdinalIgnoreCase),
						"EndsWith" => projectName.EndsWith(token.Argument!, StringComparison.OrdinalIgnoreCase),
						_ => projectName.Contains(token.Argument!, StringComparison.OrdinalIgnoreCase),
					};

				case TokenKind.Unknown:
					return null;

				case TokenKind.Text or TokenKind.ProjectName:
					string? left = Resolve(token);
					bool equal = Accept(TokenKind.Equal);
					if (!equal && !Accept(TokenKind.NotEqual))
					{
						throw new FormatException("A comparison operator was expected.");
					}

					string? right = Resolve(Next());
					return left is null || right is null ? null : string.Equals(left, right, StringComparison.OrdinalIgnoreCase) == equal;

				default:
					throw new FormatException($"Unexpected token '{token.Value}'.");
			}
		}

		private string? Resolve(Token token)
		{
			if (token.Kind == TokenKind.ProjectName)
			{
				return projectName;
			}

			if (token.Kind == TokenKind.Unknown)
			{
				return null;
			}

			if (token.Kind != TokenKind.Text)
			{
				throw new FormatException($"Unexpected operand '{token.Value}'.");
			}

			string text = token.Value.Replace("$(" + ProjectNameProperty + ")", projectName, StringComparison.OrdinalIgnoreCase);
			return text.Contains("$(", StringComparison.Ordinal) ? null : text;
		}

		private bool Accept(TokenKind kind)
		{
			if (_position < tokens.Count && tokens[_position].Kind == kind)
			{
				_position++;
				return true;
			}

			return false;
		}

		private Token Next() => _position < tokens.Count
			? tokens[_position++]
			: throw new FormatException("Unexpected end of condition.");
	}
}
