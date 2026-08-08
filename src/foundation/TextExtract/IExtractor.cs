// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Turns text into records: the contract shared by a single template and by a set of templates.
/// </summary>
/// <remarks>
/// <para>
/// An extractor is safe for concurrent use. Problems with the data or the template (an <c>abort</c> rule, a limit, a
/// timeout) never surface as exceptions; they produce a failed <see cref="ExtractResult"/>.
/// </para>
/// </remarks>
/// <seealso cref="ExtractResult"/>
public interface IExtractor
{
	/// <summary>
	/// Gets the names of the fields of the records, in declaration order.
	/// </summary>
	/// <value>A read-only list of field names.</value>
	IReadOnlyList<string> FieldNames { get; }

	/// <summary>
	/// Extracts records from a text.
	/// </summary>
	/// <param name="text">The text to analyze; it is split into lines at LF, CR LF and lone CR.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the lines are processed.</param>
	/// <returns>The records, diagnostics and statistics of the run.</returns>
	/// <remarks>
	/// <para>
	/// Cancellation is observed before the first line and after every 64th line.
	/// </para>
	/// </remarks>
	ExtractResult Extract(string text, ExtractOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Extracts records from a span of characters.
	/// </summary>
	/// <param name="text">The text to analyze; it is copied into a string once.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the lines are processed.</param>
	/// <returns>The records, diagnostics and statistics of the run.</returns>
	/// <remarks>
	/// <para>
	/// Cancellation is observed before the first line and after every 64th line.
	/// </para>
	/// </remarks>
	ExtractResult Extract(ReadOnlySpan<char> text, ExtractOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Extracts records from a reader.
	/// </summary>
	/// <param name="reader">The reader that gives the lines; it is read to its end or until reading stops and is not disposed.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the lines are processed.</param>
	/// <returns>The records, diagnostics and statistics of the run.</returns>
	/// <remarks>
	/// <para>
	/// Cancellation is observed before the first line and after every 64th line.
	/// </para>
	/// </remarks>
	ExtractResult Extract(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Extracts records from a reader, reading it asynchronously.
	/// </summary>
	/// <param name="reader">The reader that gives the lines; it is read to its end or until reading stops and is not disposed.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the records, diagnostics and statistics of the run.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// The matching work itself is synchronous. A cancelled call completes as canceled and never yields a partial result.
	/// </para>
	/// </remarks>
	Task<ExtractResult> ExtractAsync(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default);
}
