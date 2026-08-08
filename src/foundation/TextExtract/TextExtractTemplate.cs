// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Reading;
using GoldBull.TextExtract.Running;

namespace GoldBull.TextExtract;

/// <summary>
/// A parsed, validated and immutable template: its fields, states, rules and end-of-input policy.
/// </summary>
/// <remarks>
/// <para>
/// A template is read from text with <see cref="Parse"/> or <see cref="ParseOrThrow"/>. Reading checks everything that
/// can be checked without input: the syntax, the names, the options of the fields, the actions of the rules, every
/// pattern and the limits. A template with any error diagnostic is rejected as a whole.
/// </para>
/// <para>
/// The compiled template is immutable and safe for concurrent use. Each rule owns the regular expression that extracts
/// its captures, built when the template is read with the match timeout of the options. A rule whose pattern the
/// non-backtracking engine supports also owns a screen, a second regular expression built from the same text when it is
/// first needed (by reading with <see cref="TemplateOptions.RequireScreens"/>, by <see cref="Prepare(CancellationToken)"/>
/// or the first time a line is tested against the rule) and published race-safely; the only mutation of a template is that
/// publication. Every extraction owns its state, so one template serves any number of concurrent extractions. The
/// template language and its semantics are specified in the TextExtract specification.
/// </para>
/// <para>
/// A template of format version 2 or later may embed examples, an input with the records it must give. They are read with the template,
/// counted by <see cref="ExampleCount"/> and run only on request by <see cref="CheckExamples(ExtractOptions?, CancellationToken)"/>:
/// neither reading nor extracting runs an example, and a template with a failing example is a valid template.
/// </para>
/// </remarks>
/// <seealso cref="TemplateParseResult"/>
/// <seealso cref="TemplateOptions"/>
/// <seealso cref="IExtractor"/>
public sealed class TextExtractTemplate : IExtractor
{
	private readonly ReadOnlyCollection<FieldDefinition> _fields;
	private readonly ReadOnlyCollection<ColumnDefinition> _columns;
	private readonly ReadOnlyCollection<string> _keyFieldNames;
	private readonly ReadOnlyCollection<string> _stateNames;

	/// <summary>
	/// Initializes a template from the result of reading.
	/// </summary>
	/// <param name="fields">The fields in declaration order.</param>
	/// <param name="states">The states in declaration order; the first is the initial state.</param>
	/// <param name="atEnd">The end-of-input policy.</param>
	/// <param name="backtrackingRuleCount">The number of rules reported as running on the backtracking engine.</param>
	/// <param name="matchTimeout">The match timeout the regular expressions were built with.</param>
	/// <param name="formatVersion">The format version that the header of the template names.</param>
	/// <param name="examples">The embedded examples in the order of the file; empty for a template of version 1.</param>
	internal TextExtractTemplate(
		FieldDefinition[] fields,
		CompiledState[] states,
		AtEndBehavior atEnd,
		int backtrackingRuleCount,
		TimeSpan matchTimeout,
		int formatVersion,
		TemplateExample[] examples)
	{
		_fields = Array.AsReadOnly(fields);
		_columns = Array.AsReadOnly(fields.Select(static field => new ColumnDefinition(field.Name, field.Type, field.IsCollect, field.IsKey, field.IsRequired, 0)).ToArray());
		FieldIndex = new FieldNameIndex([.. fields.Select(static field => field.Name)]);
		_keyFieldNames = Array.AsReadOnly(fields.Where(static field => field.IsKey).Select(static field => field.Name).ToArray());
		_stateNames = Array.AsReadOnly(states.Select(static state => state.Name).ToArray());
		FieldTable = fields;
		RequiredFieldIndices = [.. Enumerable.Range(0, fields.Length).Where(index => fields[index].IsRequired)];
		TypedFieldIndices = [.. Enumerable.Range(0, fields.Length).Where(index => fields[index].Type != FieldType.Text)];
		DefaultedFieldIndices = [.. Enumerable.Range(0, fields.Length).Where(index => fields[index].Default is { Length: > 0 })];
		States = states;
		AtEnd = atEnd;
		BacktrackingRuleCount = backtrackingRuleCount;
		MatchTimeout = matchTimeout;
		FormatVersion = formatVersion;
		Examples = examples;
		RuleCount = states.Sum(static state => state.Rules.Length);
	}

	/// <summary>
	/// Gets the fields of the template.
	/// </summary>
	/// <value>A read-only list in declaration order.</value>
	public IReadOnlyList<FieldDefinition> Fields => _fields;

	/// <summary>
	/// Gets the names of the fields.
	/// </summary>
	/// <value>A read-only list in declaration order.</value>
	public IReadOnlyList<string> FieldNames => FieldIndex.Names;

	/// <summary>
	/// Gets the description of each column of the records.
	/// </summary>
	/// <value>
	/// A read-only list in the order of <see cref="FieldNames"/>, one column for each field; the
	/// <see cref="ColumnDefinition.TemplateIndex"/> of every column is <c>0</c>.
	/// </value>
	public IReadOnlyList<ColumnDefinition> Columns => _columns;

	/// <summary>
	/// Builds every screen of the template now, so that no extraction has to build one.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each rule.</param>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled; the screens built before stay.</exception>
	/// <remarks>
	/// <para>
	/// A screen is a form of a rule on the non-backtracking engine that rejects lines before the rule itself runs. Without this
	/// call, and unless the template was read with <see cref="TemplateOptions.RequireScreens"/>, each screen is built the first
	/// time its rule is tried, which makes the first extraction slower than the later ones. A rule for which no screen can be
	/// built stays without one. The call changes no result and a later call builds nothing more. It is safe from several
	/// threads, also while the template extracts; threads that need the same screen at the same time may each build it, and one
	/// of the builds is kept.
	/// </para>
	/// <para>
	/// Cancellation is cooperative: the token is checked before each rule, also one whose screen is already built, so a later
	/// call with a cancelled token still throws, and a template without rules returns even then. A screen that is being built
	/// is finished first.
	/// </para>
	/// </remarks>
	public void Prepare(CancellationToken cancellationToken = default)
	{
		foreach (CompiledState state in States)
		{
			foreach (CompiledRule rule in state.Rules)
			{
				cancellationToken.ThrowIfCancellationRequested();
				_ = rule.GetScreen();
			}
		}
	}

	/// <summary>
	/// Gets the names of the fields declared with the <c>key</c> option.
	/// </summary>
	/// <value>A read-only list in declaration order; empty when no field is a key.</value>
	public IReadOnlyList<string> KeyFieldNames => _keyFieldNames;

	/// <summary>
	/// Gets the names of the states.
	/// </summary>
	/// <value>A read-only list in declaration order; the first is the initial state.</value>
	public IReadOnlyList<string> StateNames => _stateNames;

	/// <summary>
	/// Gets the end-of-input policy.
	/// </summary>
	/// <value><see cref="AtEndBehavior.Emit"/> unless the template declares <c>at-end discard</c>.</value>
	public AtEndBehavior AtEnd { get; }

	/// <summary>
	/// Gets the number of rules of the template in all states.
	/// </summary>
	/// <value>The number of <c>match</c> directives.</value>
	public int RuleCount { get; }

	/// <summary>
	/// Gets the number of rules that run on the backtracking engine only.
	/// </summary>
	/// <value>
	/// The number of rules for which reading reported that the pattern uses a construct the non-backtracking engine does
	/// not support (TX0310). The number is fixed when the template is read.
	/// </value>
	public int BacktrackingRuleCount { get; }

	/// <summary>
	/// Gets the format version that the header of the template names.
	/// </summary>
	/// <value><c>1</c>, <c>2</c> or <c>3</c>: the version of the header that was in force when the template was read.</value>
	public int FormatVersion { get; }

	/// <summary>
	/// Gets the number of examples that the template embeds.
	/// </summary>
	/// <value>
	/// The number of <c>example</c> blocks of the template, whatever their name or content; <c>0</c> for a template of format
	/// version 1, which has none.
	/// </value>
	public int ExampleCount => Examples.Length;

	/// <summary>
	/// Gets the embedded examples in the order of the file, for the example check; the array is never exposed or changed.
	/// </summary>
	internal TemplateExample[] Examples { get; }

	/// <summary>
	/// Gets the field names with their ordinal lookup, shared by the records of every extraction.
	/// </summary>
	internal FieldNameIndex FieldIndex { get; }

	/// <summary>
	/// Gets the fields as an array, for the extraction loop; the array is never exposed or changed.
	/// </summary>
	internal FieldDefinition[] FieldTable { get; }

	/// <summary>
	/// Gets the zero-based positions of the <c>required</c> fields in declaration order.
	/// </summary>
	internal int[] RequiredFieldIndices { get; }

	/// <summary>
	/// Gets the zero-based positions of the fields that declare a type, in declaration order; empty for a template without a typed field.
	/// </summary>
	internal int[] TypedFieldIndices { get; }

	/// <summary>
	/// Gets the zero-based positions of the fields with a non-empty default, in declaration order; empty for a template without one.
	/// </summary>
	internal int[] DefaultedFieldIndices { get; }

	/// <summary>
	/// Gets the compiled states in declaration order; the first is the initial state.
	/// </summary>
	internal CompiledState[] States { get; }

	/// <summary>
	/// Gets the match timeout that the regular expressions of the rules were built with.
	/// </summary>
	internal TimeSpan MatchTimeout { get; }

	/// <summary>
	/// Reads a template from text.
	/// </summary>
	/// <param name="source">The template text; the empty text is a template without a header.</param>
	/// <param name="options">
	/// The limits, the match timeout and the admission options (<see cref="TemplateOptions.RequireScreens"/> and
	/// <see cref="TemplateOptions.RejectBacktrackingRisk"/>); <see langword="null"/> means
	/// <see cref="TemplateOptions.Default"/>.
	/// </param>
	/// <returns>
	/// A result that holds the template when no error diagnostic was found, and in every case all diagnostics sorted by
	/// line, then column, then code.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative or its match timeout is
	/// outside the valid range.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The method never throws for problems of the template: it reports them as diagnostics. The options are validated
	/// before any work is done.
	/// </para>
	/// </remarks>
	public static TemplateParseResult Parse(string source, TemplateOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(source);

		TemplateOptions effective = options ?? TemplateOptions.Default;
		effective.Validate();

		return TemplateReader.Read(source, effective);
	}

	/// <summary>
	/// Reads a template from text and throws when it has errors.
	/// </summary>
	/// <param name="source">The template text.</param>
	/// <param name="options">
	/// The limits, the match timeout and the admission options (<see cref="TemplateOptions.RequireScreens"/> and
	/// <see cref="TemplateOptions.RejectBacktrackingRisk"/>); <see langword="null"/> means
	/// <see cref="TemplateOptions.Default"/>.
	/// </param>
	/// <returns>The template.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative or its match timeout is
	/// outside the valid range.
	/// </exception>
	/// <exception cref="TemplateException">Thrown when the text has an error; it carries all diagnostics.</exception>
	/// <remarks>
	/// <para>
	/// The message of the exception is the text of the first error diagnostic.
	/// </para>
	/// </remarks>
	public static TextExtractTemplate ParseOrThrow(string source, TemplateOptions? options = null)
	{
		TemplateParseResult result = Parse(source, options);
		if (!result.Succeeded)
		{
			throw new TemplateException(result.Diagnostics);
		}

		return result.Template;
	}

	/// <summary>
	/// Runs the embedded examples of the template and reports each one that fails.
	/// </summary>
	/// <param name="options">The extraction options that apply to every example; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each example is extracted and while its input is processed.</param>
	/// <returns>
	/// The warnings <c>TX1110</c>, <c>TX1111</c> and <c>TX1112</c>, at most one for each example, in the order of the examples. The list
	/// is empty when every example passes and for a template of format version 1, which has none.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <remarks>
	/// <para>
	/// The input of each example is run through the template with the given options, and the records are compared with the expected
	/// ones: a field with a type by its typed value, every other field by its text. A failing example is not an error: its
	/// diagnostic is a warning and the template stays valid. A failed extraction (a limit, a timeout, <c>abort</c> or strict
	/// types) is reported by the code of its error and does not also report a difference. <see cref="Parse(string, TemplateOptions?)"/> and
	/// <c>Extract</c> never run an example. The method reads no file and changes nothing.
	/// </para>
	/// </remarks>
	public IReadOnlyList<Diagnostic> CheckExamples(ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ExtractOptions effective = ResolveOptions(options);
		return ExampleRunner.Check(this, effective, cancellationToken);
	}

	/// <summary>
	/// Extracts records from a text.
	/// </summary>
	/// <param name="text">The text to analyze; it is split into lines at LF, CR LF and lone CR.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the lines are processed.</param>
	/// <returns>The records, diagnostics and statistics of the run.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <remarks>
	/// <para>
	/// Problems with the data or the template (an <c>abort</c> rule, a limit, a match timeout) never throw: they produce a
	/// failed <see cref="ExtractResult"/> without records. Cancellation is observed before the first line and after every
	/// 64th line; a cancelled extraction returns no partial result.
	/// </para>
	/// </remarks>
	public ExtractResult Extract(string text, ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(text);

		ExtractOptions effective = ResolveOptions(options);
		return ExtractionRun.Execute(this, text, effective, cancellationToken);
	}

	/// <summary>
	/// Extracts records from a span of characters.
	/// </summary>
	/// <param name="text">The text to analyze; it is copied into a string once, unless it is longer than the input limit.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the lines are processed.</param>
	/// <returns>The records, diagnostics and statistics of the run.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <remarks>
	/// <para>
	/// The matching needs a string, so the span is copied once; the result is the one that <see cref="Extract(string, ExtractOptions?, CancellationToken)"/>
	/// gives for the same text. Cancellation is observed before the first line and after every 64th line.
	/// </para>
	/// </remarks>
	public ExtractResult Extract(ReadOnlySpan<char> text, ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ExtractOptions effective = ResolveOptions(options);
		if (text.Length > effective.Limits.MaxInputChars)
		{
			return ExtractionRun.ExecuteTooLarge(this, effective, cancellationToken);
		}

		return ExtractionRun.Execute(this, text.ToString(), effective, cancellationToken);
	}

	/// <summary>
	/// Extracts records from a reader.
	/// </summary>
	/// <param name="reader">The reader to read; it is read to its end or until reading stops and is not disposed.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the lines are processed.</param>
	/// <returns>The records, diagnostics and statistics of the run.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="reader"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <remarks>
	/// <para>
	/// Except as the next paragraph says, the reader is read through <see cref="TextReader.Read(char[], int, int)"/>, not through
	/// <see cref="TextReader.ReadLine"/>, at most 4,096 characters at a time, and split into lines at LF, CR LF and lone CR.
	/// No line is kept beyond its processing. Each line counts its length plus one against the input limit. A line is refused,
	/// with TX1002 or TX1003, as soon as it is known to be over a limit, so it is never held in full; the message of TX1003
	/// then says that the line has more than the limit instead of giving its length. The reader may be consumed up to 4,096
	/// characters past the line that ends reading. Cancellation is observed before the first line and after every 64th line.
	/// </para>
	/// <para>
	/// A reader may override only the reading of lines, so a reader whose first read of characters returns none is asked for a
	/// line through <see cref="TextReader.ReadLine"/>. When it gives one, it is read line by line in that way, with the same
	/// limits, count and messages, except that the reader holds each line in full before it can be refused. When it gives none,
	/// it has no line.
	/// </para>
	/// </remarks>
	public ExtractResult Extract(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reader);

		ExtractOptions effective = ResolveOptions(options);
		return ExtractionRun.Execute(this, reader, effective, cancellationToken);
	}

	/// <summary>
	/// Extracts records from a reader, reading it asynchronously.
	/// </summary>
	/// <param name="reader">The reader to read; it is read to its end or until reading stops and is not disposed.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the reader is read and the lines are processed.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the records, diagnostics and statistics of the run.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="reader"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter; the
	/// token is also handed to <see cref="TextReader.ReadAsync(Memory{char}, CancellationToken)"/>, through which the reader
	/// is read. A cancelled call completes as canceled, with an <see cref="OperationCanceledException"/>, and never yields a
	/// partial result. The arguments are checked before any work, so an invalid argument throws from the call itself and not
	/// from the task. The matching work is synchronous. The reading rules are those of
	/// <see cref="Extract(TextReader, ExtractOptions?, CancellationToken)"/>; a reader that is read line by line is read
	/// through <see cref="TextReader.ReadLineAsync(CancellationToken)"/>, which is handed the token as well.
	/// </para>
	/// </remarks>
	public Task<ExtractResult> ExtractAsync(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reader);

		ExtractOptions effective = ResolveOptions(options);
		return ExtractionRun.ExecuteAsync(this, reader, effective, cancellationToken);
	}

	private static ExtractOptions ResolveOptions(ExtractOptions? options)
	{
		ExtractOptions effective = options ?? ExtractOptions.Default;
		effective.Validate();
		return effective;
	}
}
