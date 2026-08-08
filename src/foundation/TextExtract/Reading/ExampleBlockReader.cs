// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Typing;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Reads the <c>example</c>, <c>input</c> and <c>expect</c> lines of a template of format version 2 or later and keeps what they declare.
/// </summary>
/// <remarks>
/// <para>
/// An <c>input</c> or <c>expect</c> line belongs to the closest <c>example</c> line before it. An <c>example</c> line that is
/// malformed opens an invalid example: its clauses are read and checked like any others, and nothing of it is kept. The checks
/// that need the declared fields (the name, the repetition and the value of each pair) run after the last line, on the accepted
/// examples only, and the model of the examples is built last, when the template has no error.
/// </para>
/// <para>
/// An instance reads one text and is not reused. The caller decides, by the format version in force, whether a line is given to
/// the reader at all, so that in a template of version 1 these words stay unknown keywords.
/// </para>
/// </remarks>
/// <param name="diagnostics">Receives the diagnostics.</param>
internal sealed class ExampleBlockReader(DiagnosticBag diagnostics)
{
	private const string TRUE_WORD = "true";
	private const string FALSE_WORD = "false";

	private readonly List<ExampleDeclaration> _examples = [];
	private ExampleDeclaration? _current;

	/// <summary>
	/// Gets a value indicating whether an <c>example</c> line has been read, accepted or not.
	/// </summary>
	/// <value><see langword="true"/> from the first <c>example</c> line on: no <c>field</c>, <c>state</c> or <c>match</c> line may follow.</value>
	internal bool IsStarted { get; private set; }

	/// <summary>
	/// Reads an <c>example</c> line.
	/// </summary>
	/// <param name="keyword">The <c>example</c> keyword.</param>
	/// <param name="tokens">The tokens of the line.</param>
	/// <param name="lineNumber">The 1-based number of the line.</param>
	/// <returns>
	/// <see langword="true"/> when the line is <c>example</c> followed by a string, so that extra tokens after it are to be reported;
	/// <see langword="false"/> when the line is malformed (TX0501) and opens an invalid example.
	/// </returns>
	internal bool TryOpen(Token keyword, List<Token> tokens, int lineNumber)
	{
		IsStarted = true;
		if (tokens.Count < 2 || tokens[1].Kind != TokenKind.String)
		{
			diagnostics.Add(DiagnosticFactory.MalformedExample(lineNumber, keyword.Column));
			_current = null;
			return false;
		}

		_current = new ExampleDeclaration { Name = tokens[1].Text, Line = lineNumber, Column = keyword.Column };
		_examples.Add(_current);
		return true;
	}

	/// <summary>
	/// Reads an <c>input</c> line.
	/// </summary>
	/// <param name="keyword">The <c>input</c> keyword.</param>
	/// <param name="tokens">The tokens of the line.</param>
	/// <param name="lineNumber">The 1-based number of the line.</param>
	/// <returns>
	/// <see langword="true"/> when the line is <c>input</c> followed by a pattern literal, so that extra tokens after it are to be
	/// reported; <see langword="false"/> when the line is dropped (TX0503 or TX0504).
	/// </returns>
	internal bool TryAddInput(Token keyword, List<Token> tokens, int lineNumber)
	{
		if (!IsStarted)
		{
			diagnostics.Add(DiagnosticFactory.ClauseOutsideExample(lineNumber, keyword.Column));
			return false;
		}

		if (tokens.Count < 2 || tokens[1].Kind != TokenKind.Pattern)
		{
			diagnostics.Add(DiagnosticFactory.MalformedInput(lineNumber, keyword.Column));
			return false;
		}

		_current?.InputLines.Add(tokens[1].Text);
		return true;
	}

	/// <summary>
	/// Reads an <c>expect</c> line.
	/// </summary>
	/// <param name="keyword">The <c>expect</c> keyword.</param>
	/// <param name="tokens">The tokens of the line.</param>
	/// <param name="lineNumber">The 1-based number of the line.</param>
	internal void ReadExpect(Token keyword, List<Token> tokens, int lineNumber)
	{
		if (!IsStarted)
		{
			diagnostics.Add(DiagnosticFactory.ClauseOutsideExample(lineNumber, keyword.Column));
			return;
		}

		if (TryReadPairs(keyword, tokens, lineNumber, out List<ExpectPair>? pairs))
		{
			_current?.Expectations.Add(new ExpectLine(lineNumber, pairs));
		}
	}

	/// <summary>
	/// Checks the pairs of every <c>expect</c> line of the accepted examples against the declared fields.
	/// </summary>
	/// <param name="fields">The accepted fields in declaration order.</param>
	/// <param name="formatVersion">The format version of the template, which decides the accepted spellings of a typed value.</param>
	/// <remarks>
	/// <para>
	/// For each pair, in the order of the file: the field must be declared, spelled as declared (TX0507); a scalar field is given
	/// once in a line (TX0508); the value must be valid for the type of the field, where the empty text always is (TX0509).
	/// </para>
	/// </remarks>
	internal void CheckPairs(IReadOnlyList<FieldDeclaration> fields, int formatVersion)
	{
		if (_examples.Count == 0)
		{
			return;
		}

		Dictionary<string, FieldDeclaration> byName = IndexByName(fields);
		foreach (ExampleDeclaration example in _examples)
		{
			foreach (ExpectLine expectation in example.Expectations)
			{
				HashSet<string> given = new(StringComparer.Ordinal);
				foreach (ExpectPair pair in expectation.Pairs)
				{
					if (!byName.TryGetValue(pair.Name, out FieldDeclaration? field))
					{
						diagnostics.Add(DiagnosticFactory.UnknownExampleField(expectation.Line, pair.NameColumn, pair.Name));
						continue;
					}

					if (!given.Add(pair.Name) && !field.IsCollect)
					{
						diagnostics.Add(DiagnosticFactory.DuplicateExampleCell(expectation.Line, pair.NameColumn, pair.Name));
					}

					if (!TryConvert(field, pair.Text, formatVersion, out _))
					{
						diagnostics.Add(DiagnosticFactory.InvalidExampleValue(expectation.Line, pair.TextColumn, field.Name, FieldTypeWords.GetWord(field.Type)));
					}
				}
			}
		}
	}

	/// <summary>
	/// Builds the model of the accepted examples.
	/// </summary>
	/// <param name="fields">The accepted fields in declaration order.</param>
	/// <param name="formatVersion">The format version of the template.</param>
	/// <returns>The examples in the order of the file.</returns>
	/// <remarks>
	/// <para>
	/// Called only when the template has no error, so every name is a declared field and every value of a typed field is valid.
	/// </para>
	/// </remarks>
	internal TemplateExample[] Build(IReadOnlyList<FieldDeclaration> fields, int formatVersion)
	{
		if (_examples.Count == 0)
		{
			return [];
		}

		Dictionary<string, FieldDeclaration> byName = IndexByName(fields);
		TemplateExample[] result = new TemplateExample[_examples.Count];
		for (int i = 0; i < result.Length; i++)
		{
			ExampleDeclaration example = _examples[i];
			StringBuilder input = new();
			foreach (string text in example.InputLines)
			{
				_ = input.Append(text).Append('\n');
			}

			ExpectedRecord[] records = new ExpectedRecord[example.Expectations.Count];
			for (int r = 0; r < records.Length; r++)
			{
				records[r] = BuildRecord(example.Expectations[r], fields, byName, formatVersion);
			}

			result[i] = new TemplateExample(example.Name, example.Line, example.Column, input.ToString(), records);
		}

		return result;
	}

	private static Dictionary<string, FieldDeclaration> IndexByName(IReadOnlyList<FieldDeclaration> fields)
	{
		Dictionary<string, FieldDeclaration> byName = new(fields.Count, StringComparer.Ordinal);
		foreach (FieldDeclaration field in fields)
		{
			byName.Add(field.Name, field);
		}

		return byName;
	}

	private static ExpectedRecord BuildRecord(ExpectLine expectation, IReadOnlyList<FieldDeclaration> fields, Dictionary<string, FieldDeclaration> byName, int formatVersion)
	{
		string[] texts = new string[fields.Count];
		string?[] canonicals = new string?[fields.Count];
		List<string>?[] items = new List<string>?[fields.Count];
		for (int i = 0; i < fields.Count; i++)
		{
			texts[i] = string.Empty;
			items[i] = fields[i].IsCollect ? [] : null;
		}

		foreach (ExpectPair pair in expectation.Pairs)
		{
			FieldDeclaration field = byName[pair.Name];
			if (field.IsCollect)
			{
				items[field.Index]!.Add(pair.Text);
			}
			else
			{
				texts[field.Index] = pair.Text;
				_ = TryConvert(field, pair.Text, formatVersion, out TypedCell? cell);
				canonicals[field.Index] = cell?.Canonical;
			}
		}

		ExpectedCell[] cells = new ExpectedCell[fields.Count];
		for (int i = 0; i < cells.Length; i++)
		{
			cells[i] = new ExpectedCell(texts[i], canonicals[i], items[i]?.ToArray());
		}

		return new ExpectedRecord(cells);
	}

	/// <summary>
	/// Converts the value of a pair with the type of its field.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="text">The text of the value.</param>
	/// <param name="formatVersion">The format version of the template.</param>
	/// <param name="cell">Receives the typed form of the text, or <see langword="null"/> when there is none.</param>
	/// <returns>
	/// <see langword="true"/> when the value is valid for the field: the field has no type, the text is empty, or the text converted;
	/// otherwise <see langword="false"/>.
	/// </returns>
	private static bool TryConvert(FieldDeclaration field, string text, int formatVersion, out TypedCell? cell)
	{
		cell = null;
		if (field.Type == FieldType.Text || text.Length == 0)
		{
			return true;
		}

		cell = TypeConversion.Convert(field.Type, text, formatVersion);
		return cell is not null;
	}

	private bool TryReadPairs(Token keyword, List<Token> tokens, int lineNumber, out List<ExpectPair> pairs)
	{
		pairs = [];
		if (tokens.Count < 2)
		{
			diagnostics.Add(DiagnosticFactory.MalformedExpectation(lineNumber, keyword.Column));
			return false;
		}

		int index = 1;
		while (true)
		{
			Token name = tokens[index];
			if (name.Kind == TokenKind.Comma)
			{
				diagnostics.Add(DiagnosticFactory.MalformedCellList(lineNumber, name.Column));
				return false;
			}

			if (name.Kind != TokenKind.Word || index + 1 >= tokens.Count || !IsValue(tokens[index + 1]))
			{
				diagnostics.Add(DiagnosticFactory.MalformedExpectation(lineNumber, keyword.Column));
				return false;
			}

			Token value = tokens[index + 1];
			pairs.Add(new ExpectPair(name.Text, name.Column, value.Text, value.Column));
			index += 2;
			if (index >= tokens.Count)
			{
				return true;
			}

			if (tokens[index].Kind != TokenKind.Comma)
			{
				diagnostics.Add(DiagnosticFactory.MalformedCellList(lineNumber, tokens[index].Column));
				return false;
			}

			index++;
			if (index >= tokens.Count)
			{
				diagnostics.Add(DiagnosticFactory.MalformedCellList(lineNumber, tokens[index - 1].Column));
				return false;
			}
		}
	}

	private static bool IsValue(Token token) => token.Kind switch
	{
		TokenKind.String => true,
		TokenKind.Word => token.Text is TRUE_WORD or FALSE_WORD || IsInteger(token.Text),
		_ => false,
	};

	private static bool IsInteger(string word)
	{
		int start = word[0] == '-' ? 1 : 0;
		if (start == word.Length)
		{
			return false;
		}

		for (int i = start; i < word.Length; i++)
		{
			if (!char.IsAsciiDigit(word[i]))
			{
				return false;
			}
		}

		return true;
	}
}
