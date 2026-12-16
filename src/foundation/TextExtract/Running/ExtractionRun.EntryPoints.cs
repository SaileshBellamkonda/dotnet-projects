// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Reading;
using GoldBull.TextExtract.Typing;

namespace GoldBull.TextExtract.Running;

internal sealed partial class ExtractionRun
{
	/// <summary>
	/// Extracts the records of a text.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="text">The text to split into lines and analyze.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the run.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TextExtractTemplate template, string text, ExtractOptions options, CancellationToken cancellationToken) =>
		Execute(template, text, options, Recorder.Create(options, isShared: false), cancellationToken);

	/// <summary>
	/// Extracts the records of a text, recording into the given recorder.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="text">The text to split into lines and analyze.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the run; it holds what was recorded only when the recorder is not shared.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TextExtractTemplate template, string text, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken).RunString(text);

	/// <summary>
	/// Extracts the records of the lines that a template set read from a reader before it stopped at a line over the line limit,
	/// recording into the given recorder.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="text">The lines before the line over the limit, each followed by a line feed, within both limits.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>
	/// The result of the run. A run that examines every line of the text fails with <c>TX1003</c> at the line after them; a run
	/// that a rule ends earlier is not affected.
	/// </returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult ExecuteCutShort(TextExtractTemplate template, string text, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken) { IsCutShort = true }.RunString(text);

	/// <summary>
	/// Reports a text that is known to exceed the input limit without having copied it.
	/// </summary>
	/// <param name="template">The template whose field names the result carries.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The failed result, with <c>TX1002</c> at line 0 and all statistics zero.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult ExecuteTooLarge(TextExtractTemplate template, ExtractOptions options, CancellationToken cancellationToken) =>
		ExecuteTooLarge(template, options, Recorder.Create(options, isShared: false), cancellationToken);

	/// <summary>
	/// Reports a text that is known to exceed the input limit without having copied it, recording into the given recorder.
	/// </summary>
	/// <param name="template">The template whose field names the result carries.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The failed result, with <c>TX1002</c> at line 0 and all statistics zero.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult ExecuteTooLarge(TextExtractTemplate template, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken).RunTooLarge();

	/// <summary>
	/// Extracts the records of a reader, one line at a time.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the run.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TextExtractTemplate template, TextReader reader, ExtractOptions options, CancellationToken cancellationToken) =>
		Execute(template, reader, options, Recorder.Create(options, isShared: false), cancellationToken);

	/// <summary>
	/// Extracts the records of a reader, one line at a time, recording into the given recorder.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the run; it holds what was recorded only when the recorder is not shared.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TextExtractTemplate template, TextReader reader, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken).RunReader(reader);

	/// <summary>
	/// Extracts the records of a reader, reading it asynchronously one line at a time.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe; it is also handed to the reader.</param>
	/// <returns>A task that returns the result of the run, or completes as canceled.</returns>
	internal static Task<ExtractResult> ExecuteAsync(TextExtractTemplate template, TextReader reader, ExtractOptions options, CancellationToken cancellationToken) =>
		ExecuteAsync(template, reader, options, Recorder.Create(options, isShared: false), cancellationToken);

	/// <summary>
	/// Extracts the records of a reader, reading it asynchronously one line at a time and recording into the given recorder.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe; it is also handed to the reader.</param>
	/// <returns>A task that returns the result of the run, or completes as canceled.</returns>
	internal static Task<ExtractResult> ExecuteAsync(TextExtractTemplate template, TextReader reader, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken).RunReaderAsync(reader);

	private ExtractResult RunString(string text)
	{
		_cancellationToken.ThrowIfCancellationRequested();
		if (text.Length > _limits.MaxInputChars)
		{
			Fail(DiagnosticFactory.InputTooLarge(0, _limits.MaxInputChars));
			return BuildResult();
		}

		int position = 0;
		while (position < text.Length)
		{
			int offset = text.AsSpan(position).IndexOfAny('\r', '\n');
			int length;
			int next;
			if (offset < 0)
			{
				length = text.Length - position;
				next = text.Length;
			}
			else
			{
				length = offset;
				next = position + offset + 1;
				if (text[next - 1] == '\r' && next < text.Length && text[next] == '\n')
				{
					next++;
				}
			}

			_lineNumber++;
			if (!ProcessLine(text, position, length))
			{
				break;
			}

			position = next;
		}

		// The line over the limit follows the text, so a run that reached the end of the text reaches that line.
		if (IsCutShort && _failure is null && _end == EndKind.None)
		{
			_lineNumber++;
			Fail(DiagnosticFactory.ReaderLineTooLong(_lineNumber, _limits.MaxLineChars));
		}

		return Complete();
	}

	private ExtractResult RunTooLarge()
	{
		_cancellationToken.ThrowIfCancellationRequested();
		Fail(DiagnosticFactory.InputTooLarge(0, _limits.MaxInputChars));
		return BuildResult();
	}

	private ExtractResult RunReader(TextReader reader)
	{
		_cancellationToken.ThrowIfCancellationRequested();
		using BoundedLineSource lines = new(reader, _limits);
		BoundedLineSource.Outcome outcome = lines.Read();
		while (AcceptReaderLine(outcome, lines.Line))
		{
			outcome = lines.Read();
		}

		return Complete();
	}

	private async Task<ExtractResult> RunReaderAsync(TextReader reader)
	{
		_cancellationToken.ThrowIfCancellationRequested();
		using BoundedLineSource lines = new(reader, _limits);
		BoundedLineSource.Outcome outcome = await lines.ReadAsync(_cancellationToken).ConfigureAwait(false);
		while (AcceptReaderLine(outcome, lines.Line))
		{
			outcome = await lines.ReadAsync(_cancellationToken).ConfigureAwait(false);
		}

		return Complete();
	}

	/// <summary>
	/// Processes what a read of a reader found: a line, or the limit that refuses the next line.
	/// </summary>
	/// <param name="outcome">What the line source found.</param>
	/// <param name="line">The line, when one was found.</param>
	/// <returns><see langword="true"/> when the next line should be read.</returns>
	private bool AcceptReaderLine(BoundedLineSource.Outcome outcome, string line)
	{
		if (outcome == BoundedLineSource.Outcome.End)
		{
			return false;
		}

		_lineNumber++;
		switch (outcome)
		{
			case BoundedLineSource.Outcome.LineTooLong:
				Fail(DiagnosticFactory.ReaderLineTooLong(_lineNumber, _limits.MaxLineChars));
				return false;
			case BoundedLineSource.Outcome.InputTooLarge:
				Fail(DiagnosticFactory.InputTooLarge(_lineNumber, _limits.MaxInputChars));
				return false;
			default:
				return ProcessLine(line, 0, line.Length);
		}
	}
}
