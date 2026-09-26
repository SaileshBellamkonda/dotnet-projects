// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.TextExtract.Reading;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Converts one legacy template: reads its lines in order, keeps the block structure, writes the output line by line
/// and verifies the produced text with the engine's reader.
/// </summary>
/// <remarks>
/// <para>
/// A legacy line yields at most one error and, when it has one, no output line, except that a state header with a bad
/// name still opens its (invalid) block. Only a blank line ends a block; comments never do and an erroneous rule line
/// does not. The informational diagnostics of a line are produced only for a line that passes every check.
/// </para>
/// </remarks>
internal sealed class LegacyTemplateConversion
{
	private const int MAX_NAME_CHARS = 64;
	private const string START_STATE = "Start";
	private const string EOF_STATE = "EOF";
	private const string END_STATE = "End";

	private readonly DiagnosticBag _diagnostics = new();
	private readonly StringBuilder _output = new();
	private readonly LegacyValueTable _values = new();
	private readonly HashSet<string> _declaredStates = new(StringComparer.Ordinal);
	private readonly List<(string Name, int Line)> _headers = [];
	private LegacyBlockKind _block = LegacyBlockKind.None;
	private string _blockName = string.Empty;
	private bool _seenHeader;
	private bool _sawValueLine;
	private bool _needsSeparation;

	private LegacyTemplateConversion()
	{
	}

	/// <summary>
	/// Converts a legacy template.
	/// </summary>
	/// <param name="legacyTemplate">The legacy text.</param>
	/// <param name="options">The validated options.</param>
	/// <returns>The result of the conversion.</returns>
	internal static ImportResult Convert(string legacyTemplate, ImportOptions options)
	{
		if (legacyTemplate.Length > options.Limits.MaxTemplateChars)
		{
			Diagnostic tooLarge = DiagnosticFactory.TextTooLarge(legacyTemplate.Length, options.Limits.MaxTemplateChars);
			return new ImportResult(null, Array.AsReadOnly<Diagnostic>([tooLarge]));
		}

		LegacyTemplateConversion conversion = new();
		return conversion.Run(legacyTemplate, options);
	}

	private ImportResult Run(string legacyTemplate, ImportOptions options)
	{
		LegacyNotice.Append(_output, options, LegacyNotice.TEMPLATE_SYNTAX);
		_output.Append("textextract 1\n\n");

		List<string> lines = LegacyText.SplitLines(legacyTemplate);
		for (int i = 0; i < lines.Count; i++)
		{
			ProcessLine(lines[i], i + 1);
		}

		CheckWholeFile();

		IReadOnlyList<Diagnostic> own = _diagnostics.ToSortedList();
		if (_diagnostics.HasErrors)
		{
			return new ImportResult(null, own);
		}

		string produced = _output.ToString();
		TemplateParseResult parsed = TextExtractTemplate.Parse(produced, new TemplateOptions { Limits = options.Limits });
		Diagnostic[] all = [.. own, .. parsed.Diagnostics];
		return new ImportResult(parsed.Succeeded ? produced : null, Array.AsReadOnly(all));
	}

	private void ProcessLine(string line, int lineNumber)
	{
		int first = LegacyText.FirstNonBlank(line);
		if (first < 0)
		{
			_block = LegacyBlockKind.None;
			_needsSeparation = false;
			_output.Append('\n');
		}
		else if (line[first] == '#')
		{
			AppendComment(line, first);
		}
		else if (IsValueLine(line))
		{
			ProcessValue(line, lineNumber);
		}
		else if (first == 0)
		{
			ProcessHeader(line, lineNumber);
		}
		else
		{
			ProcessRule(line, lineNumber);
		}
	}

	private static bool IsValueLine(string line) =>
		line.StartsWith("Value", StringComparison.Ordinal) && (line.Length == 5 || LegacyText.IsBlank(line[5]));

	private void AppendComment(string line, int hashIndex)
	{
		if (hashIndex > 0)
		{
			_output.Append("  ");
		}

		_output.Append(line.Substring(hashIndex).TrimEnd(' ', '\t')).Append('\n');
	}

	private void ProcessValue(string line, int lineNumber)
	{
		_sawValueLine = true;
		string? field = LegacyValueLineParser.Convert(line, lineNumber, _seenHeader, _values, _diagnostics);
		if (field is not null)
		{
			_output.Append(field).Append('\n');
		}
	}

	private void ProcessHeader(string line, int lineNumber)
	{
		string name = line.TrimEnd(' ', '\t');
		_headers.Add((name, lineNumber));
		_seenHeader = true;

		bool validName = NameRules.IsValidStateName(name, MAX_NAME_CHARS) && !Keywords.IsReserved(name);
		bool duplicate = validName && !_declaredStates.Add(name);
		bool separated = !_needsSeparation;
		if (!separated)
		{
			_diagnostics.Add(LegacyDiagnosticFactory.StateHeaderWithoutBlankLine(lineNumber));
		}
		else if (!validName)
		{
			_diagnostics.Add(LegacyDiagnosticFactory.InvalidStateHeader(lineNumber, name));
		}
		else if (duplicate)
		{
			_diagnostics.Add(LegacyDiagnosticFactory.DuplicateStateHeader(lineNumber, name));
		}

		if (!validName || duplicate)
		{
			_block = LegacyBlockKind.Invalid;
		}
		else if (name is EOF_STATE or END_STATE)
		{
			_block = LegacyBlockKind.Reserved;
		}
		else
		{
			_block = LegacyBlockKind.Ordinary;
		}

		_blockName = name;
		_needsSeparation = true;

		if (separated && _block != LegacyBlockKind.Invalid)
		{
			AppendHeader(name);
		}
	}

	private void AppendHeader(string name)
	{
		if (name == EOF_STATE)
		{
			_output.Append("at-end discard\n");
		}
		else if (name != END_STATE)
		{
			_output.Append("state ").Append(name).Append('\n');
		}
	}

	private void ProcessRule(string line, int lineNumber)
	{
		if (_block == LegacyBlockKind.None)
		{
			_diagnostics.Add(LegacyDiagnosticFactory.RuleOutsideBlock(lineNumber));
			return;
		}

		_needsSeparation = true;
		if (_block == LegacyBlockKind.Reserved)
		{
			_diagnostics.Add(LegacyDiagnosticFactory.ReservedStateWithRules(lineNumber, _blockName));
			return;
		}

		string? rule = LegacyRuleLineParser.Convert(line, lineNumber, _values, _diagnostics);
		if (rule is not null && _block == LegacyBlockKind.Ordinary)
		{
			_output.Append(rule).Append('\n');
		}
	}

	private void CheckWholeFile()
	{
		if (!_sawValueLine)
		{
			_diagnostics.Add(LegacyDiagnosticFactory.NoValues(1));
		}

		int start = _headers.FindIndex(static header => header.Name == START_STATE);
		if (start < 0)
		{
			_diagnostics.Add(LegacyDiagnosticFactory.MissingStartState(1));
		}
		else if (start > 0)
		{
			_diagnostics.Add(LegacyDiagnosticFactory.StartNotFirst(_headers[start].Line));
		}
	}
}
