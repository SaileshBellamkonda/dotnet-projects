// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Support;

/// <summary>
/// Shared helpers of the extraction tests: building template and input text, running an extraction through every input form,
/// rendering records in the JSON form of Appendix D and asserting records, statistics and failures.
/// </summary>
/// <remarks>
/// Template and input text is written as raw string literals in the test files, and the files have CR LF line endings, so every
/// such text goes through <see cref="Fence(string)"/>, which turns line endings into LF and ends the text with one, exactly as
/// the specification says a fence is read (Appendix E, conventions).
/// </remarks>
internal static class ExtractionSupport
{
	/// <summary>Replaces every CR LF of a text by LF, leaving any other character alone.</summary>
	/// <param name="raw">The text.</param>
	/// <returns>The text with LF line endings.</returns>
	internal static string Lf(string raw)
	{
		ArgumentNullException.ThrowIfNull(raw);
		return raw.Replace("\r\n", "\n", StringComparison.Ordinal);
	}

	/// <summary>The text of a fence: line endings as LF, and a final LF (added when missing).</summary>
	/// <param name="raw">The text of the fence, as written in a raw string literal.</param>
	/// <returns>The text.</returns>
	internal static string Fence(string raw)
	{
		string text = Lf(raw);
		return text.EndsWith('\n') ? text : text + "\n";
	}

	/// <summary>Builds a text from its lines, each ended by LF (a final one included).</summary>
	/// <param name="lines">The lines, without terminators.</param>
	/// <returns>The text.</returns>
	internal static string Lines(params ReadOnlySpan<string> lines)
	{
		StringBuilder builder = new();
		foreach (string line in lines)
		{
			builder.Append(line).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>
	/// Decodes the <c>escaped</c> form of an input of Appendix D and E: <c>\r</c>, <c>\n</c>, <c>\t</c> and <c>\\</c> stand for
	/// carriage return, line feed, tab and backslash. The text has a final line feed only when it ends with <c>\n</c>.
	/// </summary>
	/// <param name="escaped">The escaped text.</param>
	/// <returns>The text.</returns>
	internal static string Decode(string escaped)
	{
		ArgumentNullException.ThrowIfNull(escaped);
		StringBuilder builder = new(escaped.Length);
		for (int i = 0; i < escaped.Length; i++)
		{
			char c = escaped[i];
			if (c == '\\' && i + 1 < escaped.Length)
			{
				char next = escaped[i + 1];
				char? decoded = next switch
				{
					'r' => '\r',
					'n' => '\n',
					't' => '\t',
					'\\' => '\\',
					_ => null,
				};
				if (decoded is not null)
				{
					builder.Append(decoded.Value);
					i++;
					continue;
				}
			}

			builder.Append(c);
		}

		return builder.ToString();
	}

	/// <summary>Formats an integer with the invariant culture.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The text.</returns>
	internal static string Inv(long value)
	{
		return value.ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>Reads a template that must have no error and returns it (warnings and infos are allowed).</summary>
	/// <param name="template">The template text as written in a raw string literal.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The template.</returns>
	internal static TextExtractTemplate Compile(string template, TemplateOptions? options = null)
	{
		TemplateParseResult result = TextExtractTemplate.Parse(Fence(template), options);
		Assert.True(
			result.Succeeded,
			"Unexpected diagnostics: " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		Assert.NotNull(result.Template);
		return result.Template;
	}

	/// <summary>Builds the statistics of an expected result, in the order of section 3.10 of the TextExtract specification.</summary>
	/// <param name="linesRead">The lines read.</param>
	/// <param name="linesUnmatched">The lines no rule fired for.</param>
	/// <param name="ruleMatches">The rule firings.</param>
	/// <param name="recordsEmitted">The rows added.</param>
	/// <param name="recordsSuppressed">The suppressed emits.</param>
	/// <returns>The statistics.</returns>
	internal static ExtractStatistics Stats(long linesRead, long linesUnmatched, long ruleMatches, long recordsEmitted, long recordsSuppressed)
	{
		return new ExtractStatistics(linesRead, linesUnmatched, ruleMatches, recordsEmitted, recordsSuppressed);
	}

	/// <summary>Options that differ from the defaults by the extraction limits.</summary>
	/// <param name="limits">The limits.</param>
	/// <returns>The options.</returns>
	internal static ExtractOptions With(ExtractLimits limits)
	{
		return ExtractOptions.Default with { Limits = limits };
	}

	/// <summary>The runnable input forms of <see cref="InputForm"/>.</summary>
	/// <returns>All forms.</returns>
	internal static InputForm[] AllForms()
	{
		return [InputForm.String, InputForm.Span, InputForm.Reader, InputForm.CharReader, InputForm.AsyncReader, InputForm.AsyncCharReader];
	}

	/// <summary>The forms that hand the text over as a string or a span.</summary>
	/// <returns>The forms.</returns>
	internal static InputForm[] StringForms()
	{
		return [InputForm.String, InputForm.Span];
	}

	/// <summary>The forms that hand the text over as a reader, synchronously and asynchronously.</summary>
	/// <returns>The forms.</returns>
	internal static InputForm[] ReaderForms()
	{
		return [InputForm.Reader, InputForm.CharReader, InputForm.AsyncReader, InputForm.AsyncCharReader];
	}

	/// <summary>Runs an extraction over a text through one input form.</summary>
	/// <param name="template">The template.</param>
	/// <param name="text">The text.</param>
	/// <param name="form">The input form.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The result.</returns>
	internal static ExtractResult RunForm(IExtractor template, string text, InputForm form, ExtractOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(text);
		switch (form)
		{
			case InputForm.String:
				return template.Extract(text, options);
			case InputForm.Span:
				return template.Extract(text.AsSpan(), options);
			case InputForm.Reader:
			{
				using StringReader reader = new(text);
				return template.Extract(reader, options);
			}

			case InputForm.CharReader:
			{
				using CharAtATimeReader reader = new(text);
				return template.Extract(reader, options);
			}

			case InputForm.AsyncReader:
			{
				using StringReader reader = new(text);
				return RunAsync(template, reader, options);
			}

			case InputForm.AsyncCharReader:
			{
				using CharAtATimeReader reader = new(text);
				return RunAsync(template, reader, options);
			}

			default:
				throw new ArgumentOutOfRangeException(nameof(form), form, "Unknown input form.");
		}
	}

	/// <summary>Runs <c>ExtractAsync</c> on a thread-pool thread and blocks until it completes.</summary>
	/// <param name="template">The template.</param>
	/// <param name="reader">The reader, which stays open.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The result.</returns>
	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "Test helper: it blocks on a thread-pool task so that synchronous test code can drive the asynchronous form.")]
	internal static ExtractResult RunAsync(IExtractor template, TextReader reader, ExtractOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(reader);
		return Task.Run(() => template.ExtractAsync(reader, options)).GetAwaiter().GetResult();
	}

	/// <summary>Reads a template (which must be valid) and extracts over a text with the string form.</summary>
	/// <param name="template">The template text as written in a raw string literal.</param>
	/// <param name="input">The final input text.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The result.</returns>
	internal static ExtractResult Run(string template, string input, ExtractOptions? options = null)
	{
		return Compile(template).Extract(input, options);
	}

	/// <summary>Renders a text as a JSON string literal.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The literal, quotes included.</returns>
	internal static string Quote(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		StringBuilder builder = new(text.Length + 2);
		builder.Append('"');
		foreach (char c in text)
		{
			switch (c)
			{
				case '"':
					builder.Append("\\\"");
					break;
				case '\\':
					builder.Append("\\\\");
					break;
				case '\n':
					builder.Append("\\n");
					break;
				case '\r':
					builder.Append("\\r");
					break;
				case '\t':
					builder.Append("\\t");
					break;
				default:
					if (c < ' ')
					{
						builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
					}
					else
					{
						builder.Append(c);
					}

					break;
			}
		}

		return builder.Append('"').ToString();
	}

	/// <summary>Renders a record as one JSON object in the form of Appendix D: fields in declaration order, lists as arrays.</summary>
	/// <param name="record">The record.</param>
	/// <returns>The object, for example <c>{"A": "1", "B": ["x", "y"]}</c>.</returns>
	internal static string Json(ExtractRecord record)
	{
		ArgumentNullException.ThrowIfNull(record);
		StringBuilder builder = new("{");
		for (int i = 0; i < record.Count; i++)
		{
			if (i > 0)
			{
				builder.Append(", ");
			}

			builder.Append(Quote(record.FieldNames[i])).Append(": ");
			FieldValue value = record[i];
			if (value.IsList)
			{
				builder.Append('[');
				for (int j = 0; j < value.Items.Count; j++)
				{
					if (j > 0)
					{
						builder.Append(", ");
					}

					builder.Append(Quote(value.Items[j]));
				}

				builder.Append(']');
			}
			else
			{
				builder.Append(Quote(value.Text));
			}
		}

		return builder.Append('}').ToString();
	}

	/// <summary>Renders the records of a result, one JSON object each.</summary>
	/// <param name="result">The result.</param>
	/// <returns>The rendered records.</returns>
	internal static string[] Render(ExtractResult result)
	{
		ArgumentNullException.ThrowIfNull(result);
		return [.. result.Records.Select(Json)];
	}

	/// <summary>Splits the expected records of a vector, one JSON object per line, into lines; blank text is no record.</summary>
	/// <param name="expected">The expected records as written in a raw string literal.</param>
	/// <returns>The lines.</returns>
	internal static string[] ExpectedRecords(string expected)
	{
		ArgumentNullException.ThrowIfNull(expected);
		return Lf(expected).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	/// <summary>Renders a diagnostic as <c>CODE line:column</c>, the form of Appendix E.</summary>
	/// <param name="diagnostic">The diagnostic.</param>
	/// <returns>The text.</returns>
	internal static string Position(Diagnostic diagnostic)
	{
		return diagnostic.Code + " " + Inv(diagnostic.Line) + ":" + Inv(diagnostic.Column);
	}

	/// <summary>Renders the diagnostics of a result as <c>CODE line:column</c> strings, in the order returned.</summary>
	/// <param name="result">The result.</param>
	/// <returns>The rendered diagnostics.</returns>
	internal static string[] Positions(ExtractResult result)
	{
		ArgumentNullException.ThrowIfNull(result);
		return [.. result.Diagnostics.Select(Position)];
	}

	/// <summary>Asserts that a result succeeded, holds exactly the expected records, the expected statistics and no diagnostic.</summary>
	/// <param name="result">The result.</param>
	/// <param name="records">The expected records, one JSON object per line.</param>
	/// <param name="statistics">The expected statistics.</param>
	internal static void AssertSuccess(ExtractResult result, string records, ExtractStatistics statistics)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.True(
			result.Succeeded,
			"Unexpected diagnostics: " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		Assert.Empty(result.Diagnostics);
		Assert.Equal(ExpectedRecords(records), Render(result));
		Assert.Equal(statistics, result.Statistics);
	}

	/// <summary>
	/// Asserts a failed extraction (sections 3.10 and 6.3): <c>Succeeded</c> is false, <c>Records</c> is empty, the declared field names
	/// are still there, and the diagnostics hold exactly one error, which is the last one, with the expected code and input line.
	/// </summary>
	/// <param name="template">The template that was run.</param>
	/// <param name="result">The result.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected input line (0 when no line applies).</param>
	/// <param name="message">The exact expected message, or <see langword="null"/> to leave the message alone.</param>
	/// <returns>The error diagnostic.</returns>
	internal static Diagnostic AssertFailure(IExtractor template, ExtractResult result, string code, int line, string? message = null)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(result);
		Assert.False(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(template.FieldNames.ToArray(), result.FieldNames.ToArray());
		Diagnostic error = Assert.Single(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(error, result.Diagnostics[^1]);
		Assert.Equal(code, error.Code);
		Assert.Equal(line, error.Line);
		Assert.Equal(0, error.Column);
		Assert.Null(error.Source);
		if (message is not null)
		{
			Assert.Equal(message, error.Message);
		}

		return error;
	}

	/// <summary>Asserts that two results are the same in every observable respect.</summary>
	/// <param name="expected">The reference result.</param>
	/// <param name="actual">The result to compare.</param>
	internal static void AssertSameResult(ExtractResult expected, ExtractResult actual)
	{
		ArgumentNullException.ThrowIfNull(expected);
		ArgumentNullException.ThrowIfNull(actual);
		Assert.Equal(expected.Succeeded, actual.Succeeded);
		Assert.Equal(expected.FieldNames.ToArray(), actual.FieldNames.ToArray());
		Assert.Equal(Render(expected), Render(actual));
		Assert.Equal(expected.Records.Count, actual.Records.Count);
		for (int i = 0; i < expected.Records.Count; i++)
		{
			Assert.Equal(expected.Records[i], actual.Records[i]);
		}

		Assert.Equal(expected.Diagnostics.ToArray(), actual.Diagnostics.ToArray());
		Assert.Equal(expected.Statistics, actual.Statistics);
		Assert.Equal(expected.MatchedNonBlankLine, actual.MatchedNonBlankLine);
	}

	/// <summary>
	/// Runs a vector of Appendix D through every input form and asserts, for each, the records, the statistics and the absence of
	/// diagnostics. The input is a fence: its line endings become LF and it ends with one.
	/// </summary>
	/// <param name="template">The template, as written in a raw string literal.</param>
	/// <param name="input">The input, as written in a raw string literal.</param>
	/// <param name="records">The expected records, one JSON object per line (blank for none).</param>
	/// <param name="statistics">The expected statistics.</param>
	/// <param name="options">The extraction options, or <see langword="null"/> for the defaults.</param>
	/// <param name="forms">The input forms to run, or <see langword="null"/> for all.</param>
	internal static void AssertVector(string template, string input, string records, ExtractStatistics statistics, ExtractOptions? options = null, InputForm[]? forms = null)
	{
		AssertVectorText(template, Fence(input), records, statistics, options, forms);
	}

	/// <summary>As <see cref="AssertVector(string, string, string, ExtractStatistics, ExtractOptions?)"/>, with the exact input text.</summary>
	/// <param name="template">The template, as written in a raw string literal.</param>
	/// <param name="text">The exact input text.</param>
	/// <param name="records">The expected records, one JSON object per line (blank for none).</param>
	/// <param name="statistics">The expected statistics.</param>
	/// <param name="options">The extraction options, or <see langword="null"/> for the defaults.</param>
	/// <param name="forms">The input forms to run, or <see langword="null"/> for all.</param>
	internal static void AssertVectorText(string template, string text, string records, ExtractStatistics statistics, ExtractOptions? options = null, InputForm[]? forms = null)
	{
		TextExtractTemplate compiled = Compile(template);
		ExtractResult? first = null;
		foreach (InputForm form in forms ?? AllForms())
		{
			ExtractResult result = RunForm(compiled, text, form, options);
			AssertSuccess(result, records, statistics);
			Assert.Equal(compiled.FieldNames.ToArray(), result.FieldNames.ToArray());
			if (first is null)
			{
				first = result;
			}
			else
			{
				AssertSameResult(first, result);
			}
		}
	}

	/// <summary>
	/// Runs a failing extraction through the given input forms and asserts for each one the failure (code, input line and exact message)
	/// and the statistics, and that all forms report the same.
	/// </summary>
	/// <param name="template">The template, as written in a raw string literal.</param>
	/// <param name="text">The exact input text.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected input line.</param>
	/// <param name="message">The exact expected message.</param>
	/// <param name="statistics">The expected statistics.</param>
	/// <param name="options">The extraction options, or <see langword="null"/> for the defaults.</param>
	/// <param name="forms">The forms to run, or <see langword="null"/> for all.</param>
	internal static void AssertFailureVector(
		string template,
		string text,
		string code,
		int line,
		string message,
		ExtractStatistics statistics,
		ExtractOptions? options = null,
		InputForm[]? forms = null)
	{
		TextExtractTemplate compiled = Compile(template);
		ExtractResult? first = null;
		foreach (InputForm form in forms ?? AllForms())
		{
			ExtractResult result = RunForm(compiled, text, form, options);
			AssertFailure(compiled, result, code, line, message);
			Assert.Equal(statistics, result.Statistics);
			if (first is null)
			{
				first = result;
			}
			else
			{
				AssertSameResult(first, result);
			}
		}
	}

	/// <summary>Looks a culture up by name, answering the invariant culture when the platform does not provide it.</summary>
	/// <param name="name">The culture name.</param>
	/// <returns>The culture.</returns>
	internal static CultureInfo CultureOrInvariant(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		try
		{
			return CultureInfo.GetCultureInfo(name);
		}
		catch (CultureNotFoundException)
		{
			return CultureInfo.InvariantCulture;
		}
	}

	/// <summary>Asserts that a list handed out by the API cannot be modified through the interface.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="list">The list.</param>
	/// <param name="sample">An element to try to add.</param>
	internal static void AssertReadOnly<T>(IReadOnlyList<T> list, T sample)
	{
		ArgumentNullException.ThrowIfNull(list);
		Assert.False(list is T[] { Length: > 0 }, "The API handed out an array.");
		Assert.False(list is List<T>, "The API handed out a mutable List<T>.");
		if (list is IList<T> mutable)
		{
			Assert.True(mutable.IsReadOnly);
			Assert.Throws<NotSupportedException>(() => mutable.Add(sample));
		}
	}
}
