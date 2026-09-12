// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Suggests a template for the output of a command from one or more samples of that output.
/// </summary>
/// <remarks>
/// <para>
/// The suggester is a pure function of the samples and the options: it reads no file, opens no connection, uses no clock or random number and keeps no state, so the same samples always give the same suggestion and
/// the methods can be called from several threads. It is static because it holds nothing between calls.
/// </para>
/// <para>
/// It looks for one of three shapes, in this order of preference. A table is usually under a header line and gives one record for each row: either a run of adjacent lines with the same number of words, or, when the columns of
/// the header show gaps of two spaces or more and a cell holds several words or nothing, columns that start at fixed positions. Key and value lines (<c>Version: 6.5</c>, <c>Mode = fast</c>) give one record for the whole
/// sample, or one for each block when the first key opens several blocks. Text with neither shape gives one record for each line that is not blank, which is a starting point to edit and not a parser. A sample with both a table
/// and key and value lines gets the shape that explains more lines. Only the header of a table and the keys are written into the template, as text that matches itself; no value of a sample is copied.
/// </para>
/// <para>
/// Several samples give one template for all of them: the shape is read from all samples, the types from the values of all of them, and each sample is extracted on its own by the check. A record never spans two samples. With several
/// samples, the first key of a sample opens blocks when the sample has it more than once, or, when no sample shows that, when all samples with a key start with the same one and there are two or more of them. The header of a table is
/// taken from another sample when the sample with the most rows has none.
/// </para>
/// <para>
/// A template for a table with columns at fixed positions pins the start of each column with a look-behind, which the non-backtracking engine does not support, so its row rule runs on the backtracking engine and has no screen.
/// A host that turns on the strict screen option, which accepts only rules that have a screen, refuses such a template; the table then needs a template that is written by hand.
/// </para>
/// <para>
/// With <see cref="TemplateSuggestionOptions.InferTypes"/> the suggestion is a template of format version 2, and each column whose every non-empty value is valid for one of the types of the format (a Boolean, an
/// integer, an unsigned integer, a byte count, an IPv4 or IPv6 address, a MAC address or a duration) is declared with that type; the engine itself judges the values. Without it the suggestion is a template of format
/// version 1 with text columns only.
/// </para>
/// <para>
/// The suggestion checks itself: the text is read by the engine, the template is linted and each sample is extracted with it, and every diagnostic of the three steps is returned in
/// <see cref="TemplateSuggestion.Diagnostics"/>. <see cref="TemplateSuggestion.ExtractsSample"/> tells whether every sample yielded one record for each row, block or line that it has in the shape, with the values of that row, block or line. For a table that includes the lines
/// between its header, or the first row of a table without one, and its last row that are not rows, so such a line makes the flag <see langword="false"/> instead of being dropped, or taken as a row, without a word. Every line of the
/// header's words also has to be shown to be a header, by a row with a digit or a separator below it, or the flag is <see langword="false"/>; with columns at fixed positions this holds when some line is shown so. Other text after
/// the last row of a table is not judged. Lines above the header that would be passed over make the flag <see langword="false"/> too: above a header
/// borrowed from another sample for a table of words every line with the shape of a row, and otherwise such a line that looks like data, at least half of whose cells repeat a value of their column or have a digit where every value of the column has one. Prose above the header is ignored. The header of a table of words is borrowed
/// by a sample that holds it over none of its runs of rows as wide as the table, when a run as long and as wide as the longest one has no header. In such a sample the line of the header's words makes the flag <see langword="false"/> as well, because it may be data that the template drops; a real header that the sample does not show to be one, such as
/// one over rows without a digit, cannot be told from it. The shapes have limits that the check cannot cure: a row with a cell of two words or an empty cell is taken only
/// when the columns are at fixed positions (a header with a gap of two spaces or more, values that start where their column starts, no tab), every sample must have the columns at the same positions, a line that reads as a key and a
/// value is not a row of such a table, and a table with a header of several words per column needs gaps of two spaces or more between the columns to be named.
/// </para>
/// </remarks>
/// <seealso cref="TemplateSuggestion"/>
/// <seealso cref="TemplateSuggestionOptions"/>
public static class TemplateSuggester
{
	private const int MAX_SAMPLES = 16;

	/// <summary>Suggests a template for a sample.</summary>
	/// <param name="sample">The sample: the text that a command printed, with any line terminator.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The suggestion with its diagnostics; template problems are never thrown but returned in <see cref="TemplateSuggestion.Diagnostics"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="sample"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="TemplateSuggestionOptions.MaxSampleChars"/> is not positive.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="sample"/> is longer than <see cref="TemplateSuggestionOptions.MaxSampleChars"/>.</exception>
	/// <remarks>
	/// <para>
	/// The work is linear in the length of the sample, plus eight probes of the engine for each field when types are inferred. An empty sample, or one of blank lines, gives the template for lines, which reads
	/// without error and extracts nothing.
	/// </para>
	/// </remarks>
	public static TemplateSuggestion Suggest(string sample, TemplateSuggestionOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(sample);

		options ??= new TemplateSuggestionOptions();
		CheckBound(options);
		CheckLength(sample, options, nameof(sample));
		return SuggestFor([sample], options);
	}

	/// <summary>Suggests one template for several samples of the output of a command.</summary>
	/// <param name="samples">The samples, from one to sixteen of them, each of them the text that a command printed, with any line terminator.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The suggestion with its diagnostics; template problems are never thrown but returned in <see cref="TemplateSuggestion.Diagnostics"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="samples"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="TemplateSuggestionOptions.MaxSampleChars"/> is not positive.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="samples"/> is empty or holds more than sixteen samples, when a sample is <see langword="null"/>, or when a sample is longer than <see cref="TemplateSuggestionOptions.MaxSampleChars"/>.</exception>
	/// <remarks>
	/// <para>
	/// One sample gives the same suggestion as <see cref="Suggest(string, TemplateSuggestionOptions)"/>. The order of the samples decides the order of the fields of key and value lines; otherwise it matters only where two shapes, two
	/// header lines or two repeated first keys are equally good, which the earlier one wins.
	/// The work is linear in the total length of the samples, plus eight probes of the engine for each field when types are inferred.
	/// </para>
	/// </remarks>
	public static TemplateSuggestion Suggest(IReadOnlyList<string> samples, TemplateSuggestionOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(samples);

		options ??= new TemplateSuggestionOptions();
		CheckBound(options);

		// The count is judged before the copy, so a list that is far too long is not copied only to be refused; the copy is judged again, because the list may change in between.
		CheckCount(samples.Count, nameof(samples));
		string[] copy = [.. samples];
		CheckCount(copy.Length, nameof(samples));

		foreach (string sample in copy)
		{
			if (sample is null)
			{
				throw new ArgumentException("A sample is null.", nameof(samples));
			}

			CheckLength(sample, options, nameof(samples));
		}

		return SuggestFor(copy, options);
	}

	private static void CheckCount(int count, string parameterName)
	{
		if (count is 0 or > MAX_SAMPLES)
		{
			throw new ArgumentException($"{count.ToString(CultureInfo.InvariantCulture)} samples were given; from 1 to {MAX_SAMPLES.ToString(CultureInfo.InvariantCulture)} are accepted.", parameterName);
		}
	}

	private static void CheckBound(TemplateSuggestionOptions options)
	{
		if (options.MaxSampleChars < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(options), options.MaxSampleChars, "MaxSampleChars must be positive.");
		}
	}

	private static void CheckLength(string sample, TemplateSuggestionOptions options, string parameterName)
	{
		if (sample.Length > options.MaxSampleChars)
		{
			throw new ArgumentException($"The sample has {sample.Length.ToString(CultureInfo.InvariantCulture)} characters; at most {options.MaxSampleChars.ToString(CultureInfo.InvariantCulture)} are accepted.", parameterName);
		}
	}

	private static TemplateSuggestion SuggestFor(string[] samples, TemplateSuggestionOptions options)
	{
		List<IReadOnlyList<SuggestionLine>> lines = [.. samples.Select(SuggestionLines.Split)];
		SuggestionPlan plan = Choose(lines);
		if (options.InferTypes)
		{
			SuggestionTypes.Assign(plan);
		}

		string source = SuggestionWriter.Write(plan, options.InferTypes ? 2 : 1);
		return Check(source, samples, plan.ExpectedBySample);
	}

	private static SuggestionPlan Choose(List<IReadOnlyList<SuggestionLine>> samples)
	{
		SuggestionPlan? table = SuggestionTable.TryPlan(samples);
		SuggestionPlan? keys = SuggestionKeyValue.TryPlan(samples);
		if (table is not null && (keys is null || table.Evidence >= keys.Evidence))
		{
			return table;
		}

		return keys ?? SuggestionPlan.ForLines(samples);
	}

	private static TemplateSuggestion Check(string source, string[] samples, IReadOnlyList<IReadOnlyList<List<string>[]>> expectedBySample)
	{
		TemplateParseResult parsed = TextExtractTemplate.Parse(source);
		List<Diagnostic> diagnostics = [.. parsed.Diagnostics];
		if (parsed.Template is not { } template)
		{
			return new TemplateSuggestion { Source = source, Diagnostics = diagnostics.AsReadOnly() };
		}

		diagnostics.AddRange(TemplateLinter.Lint(template));
		bool extracts = true;
		for (int index = 0; index < samples.Length; index++)
		{
			ExtractResult result = template.Extract(samples[index]);
			diagnostics.AddRange(result.Diagnostics);
			extracts &= result.Succeeded && Yields(result.Records, expectedBySample[index]);
		}

		return new TemplateSuggestion
		{
			Source = source,
			Template = template,
			Diagnostics = diagnostics.AsReadOnly(),
			ExtractsSample = extracts,
		};
	}

	// Whether the records are the expected ones, in order and value by value: their number alone would let a record of another line make up for a lost one.
	private static bool Yields(IReadOnlyList<ExtractRecord> records, IReadOnlyList<List<string>[]> expected) =>
		expected.Count > 0 && records.Count == expected.Count && records.Zip(expected).All(static pair => Holds(pair.First, pair.Second));

	private static bool Holds(ExtractRecord record, List<string>[] values) =>
		Enumerable.Range(0, record.Count).All(field => ValuesOf(record[field]).SequenceEqual(values[field], StringComparer.Ordinal));

	private static IEnumerable<string> ValuesOf(FieldValue value) =>
		(value.IsList ? value.Items : [value.Text]).Where(static text => text.Length > 0);
}
