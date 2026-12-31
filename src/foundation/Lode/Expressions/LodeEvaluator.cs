// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Reads documents of the full profile and computes their data.
/// </summary>
/// <remarks>
/// <para>
/// The result of an evaluation is a document of data: no expression, reference, <c>let</c> or <c>type</c> entry is left.
/// </para>
/// </remarks>
public static class LodeEvaluator
{
	/// <summary>Reads and evaluates one document.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the data and the diagnostics.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
	public static ValueTask<LodeReadResult> EvaluateAsync(
		ReadOnlyMemory<byte> utf8,
		LodeEvaluationOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		LodeEvaluationOptions settings = options ?? new LodeEvaluationOptions();
		DocumentParser syntax = new();
		Utf8LodeReader reader = new(utf8.Span, new LodeReaderOptions
		{
			Profile = LodeProfile.Full,
			Lenient = settings.Lenient,
			RejectUnknownTags = settings.RejectUnknownTags,
			Limits = settings.Limits,
			SourceName = settings.SourceName,
		})
		{
			Syntax = syntax,
		};
		LodeReadResult result = reader.ReadDocument();
		if (result.Document is null || !syntax.HasDeferred)
		{
			return ValueTask.FromResult(result);
		}

		// The parts of the tree are not evaluated yet.
		throw new NotImplementedException();
	}
}
