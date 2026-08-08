// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Reads a catalog: the header and one entry per line, in the lexical family of templates with a full stop also a word
/// character.
/// </summary>
/// <remarks>
/// <para>
/// A catalog is read like a template, line by line and without a second pass, because no check needs the whole catalog.
/// The lexer splits each line into tokens (a lexical error drops the line), the first directive must be the header
/// <c>catalog 1</c>, and <c>entry</c> is the only other directive. The checks of an entry are made in this order: the
/// shape (TX2012), then for each of its two patterns the length (TX0302) or, when it is short enough, that it builds
/// (TX2013), then the count (TX2016, which stops the reading). An entry with any problem is dropped. A catalog with any
/// error diagnostic is rejected as a whole.
/// </para>
/// <para>
/// An instance reads one text and is not reused.
/// </para>
/// </remarks>
internal sealed class CatalogReader
{
	/// <summary>
	/// The largest number of templates that an entry may list.
	/// </summary>
	private const int MAX_TEMPLATES_PER_ENTRY = 16;

	private readonly CatalogOptions _options;
	private readonly DiagnosticBag _diagnostics = new();
	private readonly List<Token> _tokens = [];
	private readonly List<CatalogEntry> _entries = [];

	private string _line = string.Empty;
	private int _lineNumber;
	private bool _stopped;
	private bool _firstDirectiveSeen;
	private bool _headerSeen;

	private CatalogReader(CatalogOptions options)
	{
		_options = options;
	}

	/// <summary>
	/// Reads a catalog text.
	/// </summary>
	/// <param name="source">The catalog text.</param>
	/// <param name="options">The validated options.</param>
	/// <returns>The catalog when the text has no error, and every diagnostic found.</returns>
	internal static CatalogParseResult Read(string source, CatalogOptions options) => new CatalogReader(options).Run(source);

	private CatalogParseResult Run(string source)
	{
		if (source.Length > _options.MaxCatalogChars)
		{
			_diagnostics.Add(DiagnosticFactory.TextTooLarge(source.Length, _options.MaxCatalogChars));
			return new CatalogParseResult(null, _diagnostics.ToSortedList());
		}

		ReadLines(source);
		if (!_firstDirectiveSeen)
		{
			_diagnostics.Add(DiagnosticFactory.CatalogMissingHeader(1, 1));
		}

		IReadOnlyList<Diagnostic> diagnostics = _diagnostics.ToSortedList();
		if (_diagnostics.HasErrors)
		{
			return new CatalogParseResult(null, diagnostics);
		}

		return new CatalogParseResult(new TemplateCatalog([.. _entries]), diagnostics);
	}

	private void ReadLines(string source)
	{
		int position = source.Length > 0 && source[0] == '\uFEFF' ? 1 : 0;
		int lineNumber = 0;
		while (position < source.Length && !_stopped)
		{
			int end = position;
			while (end < source.Length && source[end] is not ('\n' or '\r'))
			{
				end++;
			}

			lineNumber++;
			ReadLine(source.Substring(position, end - position), lineNumber);

			if (end < source.Length)
			{
				end += source[end] == '\r' && end + 1 < source.Length && source[end + 1] == '\n' ? 2 : 1;
			}

			position = end;
		}
	}

	private void ReadLine(string line, int lineNumber)
	{
		_line = line;
		_lineNumber = lineNumber;
		_tokens.Clear();
		if (!LineLexer.TryTokenize(line, lineNumber, true, _tokens, out Diagnostic error))
		{
			_diagnostics.Add(error);
			return;
		}

		if (_tokens.Count == 0)
		{
			return;
		}

		Token first = _tokens[0];
		if (!_firstDirectiveSeen)
		{
			_firstDirectiveSeen = true;
			if (!first.IsWord(Keywords.CATALOG))
			{
				_diagnostics.Add(DiagnosticFactory.CatalogMissingHeader(lineNumber, first.Column));
			}
		}

		if (first.Kind != TokenKind.Word)
		{
			_diagnostics.Add(DiagnosticFactory.ExpectedKeyword(lineNumber, first.Column, Keywords.CATALOG_DIRECTIVES));
			return;
		}

		switch (first.Text)
		{
			case Keywords.CATALOG:
				ReadHeader(first);
				break;
			case Keywords.ENTRY:
				ReadEntry(first);
				break;
			default:
				_diagnostics.Add(DiagnosticFactory.UnknownKeyword(lineNumber, first.Column, first.Text));
				break;
		}
	}

	private void ReadHeader(Token keyword)
	{
		if (_headerSeen)
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateHeader(_lineNumber, keyword.Column, Keywords.CATALOG, "1"));
			return;
		}

		_headerSeen = true;
		if (_tokens.Count < 2)
		{
			_diagnostics.Add(DiagnosticFactory.CatalogUnsupportedVersion(_lineNumber, keyword.EndColumn, string.Empty));
			return;
		}

		Token version = _tokens[1];
		if (!version.IsWord("1"))
		{
			_diagnostics.Add(DiagnosticFactory.CatalogUnsupportedVersion(_lineNumber, version.Column, version.GetRaw(_line)));
			return;
		}

		if (_tokens.Count > 2)
		{
			Token extra = _tokens[2];
			_diagnostics.Add(DiagnosticFactory.UnexpectedToken(_lineNumber, extra.Column, extra.GetRaw(_line)));
		}
	}

	private void ReadEntry(Token keyword)
	{
		if (!TryReadShape(out string[] names))
		{
			_diagnostics.Add(DiagnosticFactory.MalformedEntry(_lineNumber, keyword.Column));
			return;
		}

		Token platform = _tokens[1];
		Token command = _tokens[2];
		Regex? platformRegex = BuildPattern(platform, "platform", @"\A(?:", @")\z");
		Regex? commandRegex = BuildPattern(command, "command", @"\A(?:", ")");
		if (platformRegex is null || commandRegex is null)
		{
			return;
		}

		if (_entries.Count >= _options.MaxEntries)
		{
			_diagnostics.Add(DiagnosticFactory.TooManyEntries(_lineNumber, keyword.Column, _options.MaxEntries));
			_stopped = true;
			return;
		}

		_entries.Add(new CatalogEntry(_entries.Count, _lineNumber, platform.Text, command.Text, names, platformRegex, commandRegex));
	}

	/// <summary>
	/// Checks the shape of an entry line: <c>entry PATTERN PATTERN uses NAME { , NAME }</c> and nothing more.
	/// </summary>
	/// <param name="names">Receives the template names in the order written when the shape is valid.</param>
	/// <returns><see langword="true"/> when the line has the shape of an entry.</returns>
	private bool TryReadShape(out string[] names)
	{
		names = [];
		if (_tokens.Count < 5
			|| _tokens[1].Kind != TokenKind.Pattern
			|| _tokens[2].Kind != TokenKind.Pattern
			|| !_tokens[3].IsWord(Keywords.USES))
		{
			return false;
		}

		List<string> found = [];
		int index = 4;
		while (true)
		{
			Token name = _tokens[index];
			if (name.Kind != TokenKind.Word
				|| found.Count >= MAX_TEMPLATES_PER_ENTRY
				|| !NameRules.IsValidTemplateName(name.Text))
			{
				return false;
			}

			found.Add(name.Text);
			index++;
			if (index == _tokens.Count)
			{
				break;
			}

			if (_tokens[index].Kind != TokenKind.Comma)
			{
				return false;
			}

			index++;
			if (index == _tokens.Count)
			{
				return false;
			}
		}

		names = [.. found];
		return true;
	}

	/// <summary>
	/// Checks the length of an entry pattern and builds its regular expression, first on its own and then wrapped.
	/// </summary>
	/// <param name="pattern">The pattern token.</param>
	/// <param name="which">The kind of pattern for the message: <c>platform</c> or <c>command</c>.</param>
	/// <param name="prefix">The text before the pattern in the wrapper.</param>
	/// <param name="suffix">The text after the pattern in the wrapper.</param>
	/// <returns>The wrapped regular expression, or <see langword="null"/> after a diagnostic was added.</returns>
	private Regex? BuildPattern(Token pattern, string which, string prefix, string suffix)
	{
		string text = pattern.Text;
		if (text.Length > _options.MaxPatternChars)
		{
			_diagnostics.Add(DiagnosticFactory.PatternTooLong(_lineNumber, pattern.Column, text.Length, _options.MaxPatternChars));
			return null;
		}

		try
		{
			// The pattern must build on its own: this keeps an unbalanced pattern from escaping the wrapper.
			_ = RegexFactory.Create(text, _options.MatchTimeout);
			return RegexFactory.Create(prefix + text + suffix, _options.MatchTimeout);
		}
		catch (RegexParseException exception)
		{
			_diagnostics.Add(DiagnosticFactory.InvalidEntryPattern(_lineNumber, pattern.Column, which, RegexFactory.Describe(exception)));
			return null;
		}
	}
}
