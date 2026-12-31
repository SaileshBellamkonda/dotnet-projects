// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Model;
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
	public static async ValueTask<LodeReadResult> EvaluateAsync(
		ReadOnlyMemory<byte> utf8,
		LodeEvaluationOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		LodeEvaluationOptions settings = options ?? new LodeEvaluationOptions();
		LodeReadResult read = Read(utf8, settings, settings.SourceName, null, out DocumentParser syntax, out int nodes);
		if (read.Document is null || !syntax.HasDeferred)
		{
			return read;
		}

		EvaluationLimits budget = new(settings.Limits ?? new LodeLimits());
		Evaluator evaluator = new(settings, budget, cancellationToken);
		SourceDocument document = new(utf8, settings.SourceName, null);
		DiagnosticBag diagnostics = new(budget.Limits.MaxDiagnostics, settings.SourceName);
		try
		{
			if (!budget.TryCountInputBytes(utf8.Length))
			{
				string largest = DiagnosticFactory.Text(budget.Limits.MaxTotalBytes);
				throw new EvaluationException(document.Report(DiagnosticCodes.GBLD0019, new TextPosition(1, 1, 0), largest));
			}

			// The values that the reader made count with those that evaluation makes.
			if (!budget.TryCountNodes(nodes))
			{
				string most = DiagnosticFactory.Text(budget.Limits.MaxNodes);
				throw new EvaluationException(document.Report(DiagnosticCodes.GBLD0012, new TextPosition(1, 1, 0), most));
			}

			LodeNode data = await evaluator.RunAsync(read.Document, document).ConfigureAwait(false);
			Collect(diagnostics, read.Diagnostics.Concat(evaluator.Warnings));
			return new LodeReadResult(data, diagnostics.ToList());
		}
		catch (EvaluationException failed)
		{
			Collect(diagnostics, read.Diagnostics.Concat(evaluator.Warnings));
			diagnostics.Add(failed.Diagnostic);
			return new LodeReadResult(null, diagnostics.ToList());
		}
	}

	// Each document bounded its own diagnostics; the operation bounds them together.
	private static void Collect(DiagnosticBag bag, IEnumerable<LodeDiagnostic> warnings)
	{
		foreach (LodeDiagnostic warning in warnings)
		{
			if (warning.Code == DiagnosticCodes.GBLD0024)
			{
				bag.Drop();
			}
			else
			{
				bag.Add(warning);
			}
		}
	}

	/// <summary>Reads one document into a tree.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="options">The options of the operation.</param>
	/// <param name="source">The name of the document.</param>
	/// <param name="nodeBudget">The most values the document may hold, when fewer than the limit of the options.</param>
	/// <param name="syntax">What read the constructs of the full profile.</param>
	/// <param name="nodes">The number of values that were read.</param>
	/// <returns>The tree and the diagnostics.</returns>
	internal static LodeReadResult Read(
		ReadOnlyMemory<byte> utf8,
		LodeEvaluationOptions options,
		string? source,
		int? nodeBudget,
		out DocumentParser syntax,
		out int nodes)
	{
		syntax = new DocumentParser();
		Utf8LodeReader reader = new(utf8.Span, new LodeReaderOptions
		{
			Profile = LodeProfile.Full,
			Lenient = options.Lenient,
			RejectUnknownTags = options.RejectUnknownTags,
			Limits = options.Limits,
			SourceName = source,
			IgnoresSchema = options.IgnoresSchema,
		})
		{
			Syntax = syntax,
			NodeBudget = nodeBudget,
		};
		LodeReadResult result = reader.ReadDocument();
		nodes = reader.Nodes;
		return result;
	}
}
