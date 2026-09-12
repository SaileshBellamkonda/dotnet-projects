// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Parses CLI output into records with TextExtract templates: the <see cref="ICliOutputParser"/> that the engine of <c>UseTextExtractTemplates</c> creates.
/// </summary>
/// <remarks>
/// <para>
/// The parser asks an <see cref="ITextExtractTemplateProvider"/> for the template set of a platform and a command (or for the template that a caller names), runs it over the output and maps
/// every record of the result to a <see cref="ParsedRecord"/>. A scalar field becomes an entry of <see cref="ParsedRecord.Values"/> and a list field an entry of
/// <see cref="ParsedRecord.ListValues"/>; the key is the field name in lower case with the invariant culture, the contract that the records of NetTiller have always had (the field names of the
/// bundled templates are upper case). A value that a record does not have is the empty text.
/// </para>
/// <para>
/// A field that a template of format version 2 or later declares with a type (<c>as int</c>) also becomes an entry of <see cref="ParsedRecord.TypedValues"/>, under the same key, in every record: the number, the
/// flag or the canonical text when the cell holds a valid text, and <see cref="ParsedValue.Absent"/> when the cell is empty or its text is not valid for the type. The captured text stays in
/// <see cref="ParsedRecord.Values"/> in every case. The declared type of a column is the type in the first template of the set that has a field of that name (ignoring case), which is the template that the column of a joined
/// set comes from. A set of templates of format version 1, and a template of format version 2 or later without a typed field, give records with no typed values.
/// </para>
/// <para>
/// The outcome is <see cref="ParseStatus.TemplateNotFound"/> when no template is found, <see cref="ParseStatus.Failed"/> when a template is found but cannot be built, has errors or its extraction
/// fails (an abort, a limit, a timeout, a text that is not valid for its type while <see cref="ExtractOptions.StrictTypes"/> is set), and <see cref="ParseStatus.Parsed"/> when the extraction
/// gives records. An extraction that succeeds with no record is <see cref="ParseStatus.Empty"/> when a rule of the first template of the set matched a line that is not blank
/// (<see cref="ExtractResult.MatchedNonBlankLine"/>), and <see cref="ParseStatus.Failed"/> otherwise: for an output without a line, for an output that the first template does not fit and
/// for one of which it matched only blank lines.
/// Nothing is thrown for these cases, nor for a template source that is unusable or a catalog match that times out. A cancellation is no outcome: it is thrown as <see cref="OperationCanceledException"/>.
/// </para>
/// <para>
/// An outcome of a run has the counters of the engine (<see cref="ParseOutcome.Statistics"/>) and the warnings of the run (<see cref="ParseOutcome.Warnings"/>); a <see cref="ParseStatus.Parsed"/>
/// or <see cref="ParseStatus.Empty"/> one has the key columns (<see cref="ParseOutcome.KeyFields"/>) in lower case, as the keys of the records are. A failure that has a diagnostic code
/// names it in <see cref="ParseOutcome.Failure"/>: the first error, or <c>TX1010</c> of the first template; an output without a line, an output of which only blank lines matched, a source that cannot be used and a lookup that times out have none.
/// </para>
/// <para>
/// The <see cref="ParseOutcome.Error"/> text never quotes the device output: it is made of fixed wording, the name of the template, diagnostic codes with their names and, for a problem in a template or
/// a catalog, its line and column. The messages of the diagnostics are not forwarded, because the message of an abort diagnostic echoes a line of the input.
/// </para>
/// <para>
/// A platform is looked up exactly as it is written, once per call. The platforms that a device type falls back to (for example <c>cisco_ios</c> for <c>cisco_xe</c>) belong to the driver of the device type, and
/// the session, the structured chain, the workflow steps and the Durable Task activities of NetTiller ask this parser for them one after the other.
/// </para>
/// <para>
/// The parser is thread-safe: it holds only the provider and its options, which do not change, and the compiled templates are immutable. It is meant to be a singleton shared by every session.
/// </para>
/// </remarks>
public sealed class TextExtractCliOutputParser : ICliOutputParser
{
	private const string NO_TEMPLATE_FOR_COMMAND = "No template matches the platform and the command.";
	private const string LOOKUP_TIMED_OUT = "Selecting a template for the command timed out.";
	private const string SOURCE_UNUSABLE = "The template source could not be used.";
	private const string NAMED_TEMPLATE_UNKNOWN = "The named template is not known.";

	private readonly ITextExtractTemplateProvider _provider;

	private readonly ExtractOptions _options;

	/// <summary>Initializes a new instance of the <see cref="TextExtractCliOutputParser"/> class.</summary>
	/// <param name="provider">The provider of the templates.</param>
	/// <param name="options">
	/// The options of every extraction, or <see langword="null"/> for <see cref="ExtractOptions.Default"/>. The parser applies <see cref="ExtractOptions.Limits"/> and <see cref="ExtractOptions.StrictTypes"/>.
	/// <see cref="ExtractOptions.Trace"/> and <see cref="ExtractOptions.Drift"/> must be <see langword="null"/>: an outcome has no place for them, and a trace holds device text.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> or the limits of <paramref name="options"/> are <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A limit is zero or negative; the exception names the limit.</exception>
	/// <exception cref="ArgumentException"><paramref name="options"/> ask for a trace or for drift signals.</exception>
	public TextExtractCliOutputParser(ITextExtractTemplateProvider provider, ExtractOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(provider);

		ExtractOptions effective = options ?? ExtractOptions.Default;
		if (effective.Trace is not null || effective.Drift is not null)
		{
			throw new ArgumentException("The parser records neither a trace nor drift signals: Trace and Drift must be null.", nameof(options));
		}

		TemplateOptionsGuard.ThrowIfInvalid(effective);

		_provider = provider;
		_options = effective;
	}

	/// <summary>Gets the run of a template set over an output. A test replaces it to stand in for an engine that fails.</summary>
	internal Func<TemplateSet, string, ExtractOptions, CancellationToken, ExtractResult> Extract { get; init; } =
		static (set, text, options, cancellationToken) => set.Extract(text, options, cancellationToken);

	/// <summary>Attempts to parse <paramref name="rawOutput"/> with a TextExtract template.</summary>
	/// <param name="platform">The template platform name derived from the device type, for example <c>cisco_ios</c>; it is looked up as it is.</param>
	/// <param name="command">The command whose output is parsed, trimmed by the caller; it is not consulted when a template is named.</param>
	/// <param name="rawOutput">The sanitized output.</param>
	/// <param name="hostname">Not used: the catalog format has no hostname-scoped templates.</param>
	/// <param name="templateName">
	/// A template name, or <see langword="null"/>, empty or blank to look a template up by <paramref name="platform"/> and <paramref name="command"/>. A name selects that one template; it is
	/// run as a set of one template.
	/// </param>
	/// <param name="cancellationToken">A token that the engine observes before the first line and after every 64th line of each template.</param>
	/// <returns>
	/// <see cref="ParseStatus.Parsed"/> with one record per row; <see cref="ParseStatus.Empty"/> when the template matched a line that is not blank and finds no row; <see cref="ParseStatus.TemplateNotFound"/> when there
	/// is no entry for the platform and the command, or the named template is not known; otherwise <see cref="ParseStatus.Failed"/>. The error text is fixed wording, template names and diagnostic
	/// codes, never a line of the output.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/>, <paramref name="command"/> or <paramref name="rawOutput"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The engine observed that <paramref name="cancellationToken"/> was cancelled; a cancelled extraction is never a <see cref="ParseStatus.Failed"/> outcome.</exception>
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(rawOutput);

		return Attempt(platform, command, rawOutput, templateName, cancellationToken);
	}

	private ParseOutcome Attempt(string platform, string command, string rawOutput, string? templateName, CancellationToken cancellationToken)
	{
		try
		{
			return string.IsNullOrWhiteSpace(templateName)
				? ParseByLookup(platform, command, rawOutput, cancellationToken)
				: ParseByName(templateName, rawOutput, cancellationToken);
		}
		catch (RegexMatchTimeoutException)
		{
			// The message and the Input of the exception are deliberately dropped: the exception holds the text that was being matched.
			return Failed(LOOKUP_TIMED_OUT);
		}
		catch (IOException)
		{
			return Failed(SOURCE_UNUSABLE);
		}
		catch (UnauthorizedAccessException)
		{
			return Failed(SOURCE_UNUSABLE);
		}
		catch (TemplateCatalogException exception)
		{
			// The message of this exception is made of a description of the source and diagnostic codes with positions, so it holds no output.
			return Failed(exception.Message);
		}
	}

	private ParseOutcome ToOutcome(TemplateSet set, string firstTemplate, string rawOutput, CancellationToken cancellationToken)
	{
		ExtractResult result = Extract(set, rawOutput, _options, cancellationToken);
		ParseStatistics statistics = ToStatistics(result.Statistics);
		IReadOnlyList<ParseWarning> warnings = DiagnosticSummary.WarningsOf(result.Diagnostics);
		if (!result.Succeeded)
		{
			return Failed($"The template '{set.Name}' failed", result.Diagnostics) with
			{
				Failure = DiagnosticSummary.FailureOf(result.Diagnostics, result.FailureRuleLine),
				Warnings = warnings,
				Statistics = statistics,
			};
		}

		if (result.Records.Count > 0)
		{
			return new ParseOutcome(ParseStatus.Parsed, ToRecords(set, result), null) { Warnings = warnings, Statistics = statistics, KeyFields = ToKeyFields(set) };
		}

		// Only the first template decides: it provides the rows. A match of a blank line says nothing about what the device printed, so an output of which the template matched
		// only blank lines is not one it is known to fit.
		if (result.MatchedNonBlankLine)
		{
			return new ParseOutcome(ParseStatus.Empty, [], null) { Warnings = warnings, Statistics = statistics, KeyFields = ToKeyFields(set) };
		}

		ParseWarning? unfit = warnings.FirstOrDefault(warning => string.Equals(warning.Code, DiagnosticCodes.TX1010, StringComparison.Ordinal) && string.Equals(warning.Template, firstTemplate, StringComparison.Ordinal));
		ParseOutcome failed = Failed(unfit is null
			? $"The template '{set.Name}' produced no records."
			: $"The template '{set.Name}' produced no records ({DiagnosticCodes.TX1010}: no rule matched any line).");
		return failed with
		{
			Failure = unfit is null ? null : new ParseFailure(unfit.Code, unfit.Template, 0, 0),
			Warnings = warnings,
			Statistics = statistics,
		};
	}

	private static ParseStatistics ToStatistics(ExtractStatistics statistics) =>
		new(statistics.LinesRead, statistics.LinesUnmatched, statistics.RuleMatches, statistics.RecordsEmitted, statistics.RecordsSuppressed);

	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The key fields are written as the keys of ParsedRecord are, which are lower case by the long-standing contract of the NetTiller records.")]
	private static ReadOnlyCollection<string> ToKeyFields(TemplateSet set) =>
		Array.AsReadOnly(set.Columns.Where(static column => column.IsKey).Select(static column => column.Name.ToLowerInvariant()).ToArray());

	/// <summary>Finds the declared type of each column of a result: the type of the first template of the set with a field of that name.</summary>
	/// <param name="set">The set that made the result.</param>
	/// <param name="columns">The names of the columns of the result.</param>
	/// <returns>The type of each column in the order of <paramref name="columns"/>; <see langword="null"/> when no column is typed, which is always the case for a set of templates of format version 1.</returns>
	internal static FieldType[]? DeclaredTypes(TemplateSet set, IReadOnlyList<string> columns)
	{
		// A template of format version 1 declares no type, so a set made only of them needs no scan.
		if (set.Templates.All(static template => template.FormatVersion < 2))
		{
			return null;
		}

		// The first template that has the name decides, as it does when the set joins its columns.
		Dictionary<string, FieldType> types = new(StringComparer.OrdinalIgnoreCase);
		foreach (TextExtractTemplate template in set.Templates)
		{
			foreach (FieldDefinition field in template.Fields)
			{
				_ = types.TryAdd(field.Name, field.Type);
			}
		}

		FieldType[] declared = new FieldType[columns.Count];
		bool typed = false;
		for (int i = 0; i < declared.Length; i++)
		{
			// A column that no template declares has no known type, so it is text like an undeclared field.
			declared[i] = types.TryGetValue(columns[i], out FieldType type) ? type : FieldType.Text;
			typed |= declared[i] != FieldType.Text;
		}

		return typed ? declared : null;
	}

	/// <summary>Converts the typed form of a cell of a typed column.</summary>
	/// <param name="value">The cell.</param>
	/// <returns>The number, the flag or the canonical text of a typed cell; <see cref="ParsedValue.Absent"/> for a cell that has no typed form.</returns>
	private static ParsedValue ToParsedValue(FieldValue value)
	{
		if (value.TryGetInt64(out long integer))
		{
			return ParsedValue.FromInteger(integer);
		}

		if (value.TryGetUInt64(out ulong unsignedInteger))
		{
			return ParsedValue.FromUnsignedInteger(unsignedInteger);
		}

		if (value.TryGetBoolean(out bool flag))
		{
			return ParsedValue.FromBoolean(flag);
		}

		// An address, a hardware address and a duration have the canonical text as their typed form; a cell without a typed form has the type Text.
		return value.Type == FieldType.Text ? ParsedValue.Absent : ParsedValue.FromText(value.Canonical);
	}

	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The keys of ParsedRecord are lower case by the long-standing contract of the NetTiller records; the field names of the bundled templates are upper case.")]
	private static ReadOnlyCollection<ParsedRecord> ToRecords(TemplateSet set, ExtractResult result)
	{
		string[] keys = new string[result.FieldNames.Count];
		for (int i = 0; i < keys.Length; i++)
		{
			keys[i] = result.FieldNames[i].ToLowerInvariant();
		}

		FieldType[]? declared = DeclaredTypes(set, result.FieldNames);

		ParsedRecord[] records = new ParsedRecord[result.Records.Count];
		for (int row = 0; row < records.Length; row++)
		{
			ExtractRecord source = result.Records[row];
			Dictionary<string, string> values = new(StringComparer.Ordinal);
			Dictionary<string, IReadOnlyList<string>> lists = new(StringComparer.Ordinal);
			Dictionary<string, ParsedValue>? typed = null;
			for (int i = 0; i < keys.Length; i++)
			{
				// The type is a property of the value, not of the column: a joined set can hold a list in one row and the empty text in another.
				FieldValue value = source[i];
				if (value.IsList)
				{
					lists[keys[i]] = value.Items;
				}
				else
				{
					values[keys[i]] = value.Text;

					// The captured text stays in the scalar map; a typed column also gets its typed form, absent when the cell has none.
					if (declared is not null && declared[i] != FieldType.Text)
					{
						typed ??= new Dictionary<string, ParsedValue>(StringComparer.Ordinal);
						typed[keys[i]] = ToParsedValue(value);
					}
				}
			}

			ReadOnlyDictionary<string, string> scalars = new(values);
			ReadOnlyDictionary<string, IReadOnlyList<string>> collected = new(lists);
			records[row] = typed is null
				? new ParsedRecord(scalars, collected)
				: new ParsedRecord(scalars, collected) { TypedValues = new ReadOnlyDictionary<string, ParsedValue>(typed) };
		}

		return Array.AsReadOnly(records);
	}

	private static ParseOutcome Failed(string error) => new(ParseStatus.Failed, [], error);

	private static ParseOutcome Failed(string wording, IReadOnlyList<Diagnostic> diagnostics)
	{
		string detail = DiagnosticSummary.Describe(diagnostics);
		return Failed(detail.Length == 0 ? wording + "." : wording + ": " + detail + ".");
	}

	// A provider reports a source that is unusable with an InvalidOperationException (see ITextExtractTemplateProvider). Only the two calls of the provider are guarded:
	// one that comes out of the engine run or of the record mapping is a defect and propagates.
	private TAnswer AskSource<TAnswer>(Func<ITextExtractTemplateProvider, TAnswer> ask)
	{
		try
		{
			return ask(_provider);
		}
		catch (InvalidOperationException exception) when (exception is not TemplateCatalogException)
		{
			// The message of the exception is not forwarded, because the parser cannot vouch for it.
			throw new TemplateCatalogException(SOURCE_UNUSABLE, exception);
		}
	}

	private ParseOutcome ParseByLookup(string platform, string command, string rawOutput, CancellationToken cancellationToken)
	{
		LibraryLookup? lookup = AskSource(provider => provider.Find(platform, command));
		if (lookup is null)
		{
			return new ParseOutcome(ParseStatus.TemplateNotFound, [], NO_TEMPLATE_FOR_COMMAND);
		}

		if (!lookup.Succeeded)
		{
			return Failed(
				string.Create(CultureInfo.InvariantCulture, $"The templates of the catalog entry at line {lookup.Entry.Line} could not be built"),
				lookup.Diagnostics) with
			{
				Failure = DiagnosticSummary.FailureOf(lookup.Diagnostics, 0),
			};
		}

		// The set of an entry names its templates as the entry does.
		return ToOutcome(lookup.Set, lookup.Entry.TemplateNames[0], rawOutput, cancellationToken);
	}

	private ParseOutcome ParseByName(string templateName, string rawOutput, CancellationToken cancellationToken)
	{
		TemplateParseResult parsed = AskSource(provider => provider.GetTemplate(templateName));
		if (parsed.Template is not { } template)
		{
			return TemplateResultRules.IsNotKnown(parsed)
				? new ParseOutcome(ParseStatus.TemplateNotFound, [], NAMED_TEMPLATE_UNKNOWN)
				: Failed($"The template '{templateName}' has errors", parsed.Diagnostics) with { Failure = FailureOfNamed(templateName, parsed.Diagnostics) };
		}

		// A named template runs as a set of one template, so that its diagnostics carry its name as their source.
		TemplateSetResult created = TemplateSet.Create(templateName, [template], [templateName]);
		return created.Set is { } set
			? ToOutcome(set, templateName, rawOutput, cancellationToken)
			: Failed($"The template '{templateName}' could not be built", created.Diagnostics) with { Failure = FailureOfNamed(templateName, created.Diagnostics) };
	}

	/// <summary>Says why a named template could not be run. A provider need not name the template in its diagnostics, so the name that was asked for stands in.</summary>
	/// <param name="templateName">The name that was asked for.</param>
	/// <param name="diagnostics">The diagnostics of reading or building the template.</param>
	/// <returns>The failure, or <see langword="null"/> when there is no error.</returns>
	private static ParseFailure? FailureOfNamed(string templateName, IReadOnlyList<Diagnostic> diagnostics)
	{
		ParseFailure? failure = DiagnosticSummary.FailureOf(diagnostics, 0);
		return failure is { Template: null } ? failure with { Template = templateName } : failure;
	}
}
