// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <summary>A search filter, read by RFC 4515, so that the attributes it names are known and every value is escaped.</summary>
/// <remarks>The filter is written again from what was read. An extensible match is refused: it need not name the attribute it reads.</remarks>
internal static class LdapFilter
{
	private const string INVALID = "The filter is not one of RFC 4515 with attribute names and placeholders for the values; extensible matches are refused.";
	private const string UNUSED = "Every value of the filter needs a placeholder, and every placeholder a value.";
	private const int MAX_LENGTH = 8192;
	private const int MAX_DEPTH = 32;

	public static (string Filter, IReadOnlyList<string> Attributes) Build(string template, IReadOnlyList<string> values)
	{
		if (string.IsNullOrEmpty(template) || template.Length > MAX_LENGTH)
		{
			throw new FormatException(INVALID);
		}

		Reader reader = new(template, values);
		reader.ReadFilter(0);
		return reader.Finish();
	}

	public static string Escape(string value)
	{
		StringBuilder text = new(value.Length);
		foreach (char character in value)
		{
			if (character is '(' or ')' or '*' or '\\' || character < ' ')
			{
				_ = text.Append(CultureInfo.InvariantCulture, $"\\{(int)character:x2}");
			}
			else
			{
				_ = text.Append(character);
			}
		}

		return text.ToString();
	}

	private sealed class Reader(string template, IReadOnlyList<string> values)
	{
		private readonly StringBuilder _output = new();
		private readonly List<string> _attributes = [];
		private readonly HashSet<int> _used = [];
		private int _position;

		public void ReadFilter(int depth)
		{
			if (depth >= MAX_DEPTH)
			{
				throw new FormatException(INVALID);
			}

			Expect('(');
			char first = Peek();
			if (first is '&' or '|' or '!')
			{
				Take();
				int count = 0;
				do
				{
					ReadFilter(depth + 1);
					count++;
				}
				while (Peek() == '(' && first != '!');
			}
			else
			{
				ReadItem();
			}

			Expect(')');
		}

		public (string, IReadOnlyList<string>) Finish()
		{
			if (_position != template.Length)
			{
				throw new FormatException(INVALID);
			}

			return _used.Count == values.Count && _output.Length <= MAX_LENGTH * 2
				? (_output.ToString(), _attributes)
				: throw new FormatException(UNUSED);
		}

		private void ReadItem()
		{
			int start = _position;
			while (_position < template.Length && template[_position] is not ('=' or '<' or '>' or '~' or ':' or '(' or ')'))
			{
				_position++;
			}

			string[] parts = template[start.._position].Split(';');
			if (!LdapAttributes.IsName(parts[0])
				|| !parts.Skip(1).All(static option => option.Length > 0 && option.All(static character => char.IsAsciiLetterOrDigit(character) || character == '-')))
			{
				throw new FormatException(INVALID);
			}

			_attributes.Add(parts[0]);
			_ = _output.Append(template, start, _position - start);
			bool equality = Peek() == '=';
			if (Peek() is '<' or '>' or '~')
			{
				Take();
			}

			Expect('=');
			ReadValue(equality);
		}

		private void ReadValue(bool wildcards)
		{
			while (Peek() != ')')
			{
				char character = Peek();
				if (character is '(' or '\0' || (character == '*' && !wildcards))
				{
					throw new FormatException(INVALID);
				}

				if (character == '*')
				{
					Take();
				}
				else if (character == '\\')
				{
					if (_position + 2 >= template.Length || !char.IsAsciiHexDigit(template[_position + 1]) || !char.IsAsciiHexDigit(template[_position + 2]))
					{
						throw new FormatException(INVALID);
					}

					_ = _output.Append(template, _position, 3);
					_position += 3;
				}
				else if (!TryReadPlaceholder())
				{
					_ = _output.Append(Escape(template.Substring(_position, 1)));
					_position++;
				}
			}
		}

		// "{n}" is a placeholder; any other brace is a letter of the value
		private bool TryReadPlaceholder()
		{
			if (template[_position] != '{')
			{
				return false;
			}

			int end = template.IndexOf('}', _position + 1);
			if (end < 0 || !int.TryParse(template.AsSpan(_position + 1, end - _position - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int index))
			{
				return false;
			}

			if (index >= values.Count || values[index] is not { } value || value.Length > MAX_LENGTH)
			{
				throw new FormatException(UNUSED);
			}

			_ = _used.Add(index);
			_ = _output.Append(Escape(value));
			_position = end + 1;
			return true;
		}

		private char Peek() => _position < template.Length ? template[_position] : throw new FormatException(INVALID);

		private void Take() => _ = _output.Append(template[_position++]);

		private void Expect(char character)
		{
			if (Peek() != character)
			{
				throw new FormatException(INVALID);
			}

			Take();
		}
	}
}
