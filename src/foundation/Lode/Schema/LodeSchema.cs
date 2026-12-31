// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Schema;

/// <summary>
/// A loaded schema, which validates values against one of its types.
/// </summary>
/// <remarks>
/// <para>
/// A schema does not change once it is loaded, so one instance serves any number of validations at the same time.
/// </para>
/// </remarks>
public sealed partial class LodeSchema
{
	private readonly TypeModel _model;
	private readonly SchemaScope _names;
	private readonly LodeSchemaOptions _options;

	private LodeSchema(TypeModel model, SchemaScope names, LodeSchemaOptions options)
	{
		_model = model;
		_names = names;
		_options = options;
		TypeNames = [.. names.Types.Keys];
	}

	/// <summary>Gets the names of the types at the root of the schema.</summary>
	/// <value>The declared and the imported names.</value>
	public IReadOnlyList<string> TypeNames { get; }

	/// <summary>Loads a schema document.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the schema or its diagnostics.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
	public static ValueTask<LodeSchemaLoadResult> LoadAsync(
		ReadOnlyMemory<byte> utf8,
		LodeSchemaOptions? options = null,
		CancellationToken cancellationToken = default)
		=> LoadAsync(utf8, options, default, cancellationToken);

	private static async ValueTask<LodeSchemaLoadResult> LoadAsync(
		ReadOnlyMemory<byte> utf8,
		LodeSchemaOptions? options,
		Spent spent,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		LodeSchemaOptions settings = options ?? new LodeSchemaOptions();
		LodeLimits limits = settings.Limits ?? new LodeLimits();
		DiagnosticBag diagnostics = new(limits.MaxDiagnostics, settings.SourceName);
		SourceDocument document = new(utf8, settings.SourceName, null);
		if (utf8.Length > limits.MaxSchemaBytes)
		{
			diagnostics.Add(document.Report(DiagnosticCodes.GBLD0514, default, DiagnosticFactory.Text(limits.MaxSchemaBytes)));
			return new LodeSchemaLoadResult(null, diagnostics.ToList());
		}

		// A schema is evaluated without host functions, whatever the program registers.
		LodeEvaluationOptions evaluation = new() { Limits = limits, SourceName = settings.SourceName, ImportResolver = settings.ImportResolver };
		LodeReadResult read = LodeEvaluator.Read(utf8, evaluation, settings.SourceName, null, out DocumentParser syntax, out int nodes);
		if (read.Document is not { } root)
		{
			return new LodeSchemaLoadResult(null, read.Diagnostics);
		}

		EvaluationLimits budget = new(limits) { MaxImportBytes = limits.MaxSchemaBytes };
		budget.ResolveTime -= spent.ResolveTime;
		for (int import = 0; import < spent.Imports; import++)
		{
			budget.TryCountImport();
		}

		if (!budget.TryCountInputBytes(spent.Bytes + utf8.Length))
		{
			diagnostics.Add(document.Report(DiagnosticCodes.GBLD0019, new TextPosition(1, 1, 0), DiagnosticFactory.Text(limits.MaxTotalBytes)));
			return new LodeSchemaLoadResult(null, diagnostics.ToList());
		}

		// The values that the reader made count with those that evaluation makes.
		if (!budget.TryCountNodes(nodes))
		{
			diagnostics.Add(document.Report(DiagnosticCodes.GBLD0012, new TextPosition(1, 1, 0), DiagnosticFactory.Text(limits.MaxNodes)));
			return new LodeSchemaLoadResult(null, diagnostics.ToList());
		}

		Evaluator evaluator = new(evaluation, budget, cancellationToken);
		try
		{
			if (syntax.HasDeferred)
			{
				await evaluator.RunAsync(root, document).ConfigureAwait(false);
			}

			SchemaDocumentParser parser = new(limits, evaluator.Imported, diagnostics);
			SchemaScope names = parser.Build(root, document);
			if (!diagnostics.HasErrors)
			{
				await CompleteDefaultsAsync(parser, limits, evaluator, diagnostics, document, cancellationToken).ConfigureAwait(false);
			}

			foreach (LodeDiagnostic warning in read.Diagnostics.Concat(evaluator.Warnings))
			{
				diagnostics.Add(warning);
			}

			LodeSchema? schema = diagnostics.HasErrors ? null : new LodeSchema(parser.Model, names, settings);
			return new LodeSchemaLoadResult(schema, diagnostics.ToList());
		}
		catch (EvaluationException failed)
		{
			diagnostics.Add(failed.Diagnostic);
			return new LodeSchemaLoadResult(null, diagnostics.ToList());
		}
	}

	/// <summary>Reads a document of the data profile and validates it.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="sourceName">The name of the document, which its diagnostics carry.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the value with its defaults, or every violation.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
	public async ValueTask<LodeReadResult> ValidateAsync(
		ReadOnlyMemory<byte> utf8,
		string? sourceName = null,
		CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		SourcePositions positions = new();
		Utf8LodeReader reader = new(utf8.Span, new LodeReaderOptions { Limits = _options.Limits, SourceName = sourceName }) { Positions = positions };
		LodeReadResult read = reader.ReadDocument();
		if (read.Document is not { } value)
		{
			return read;
		}

		TextPosition at = positions.Values.GetValueOrDefault(value, new TextPosition(1, 1, 0));
		SourceDocument document = new(utf8, sourceName, null);
		return await CheckAsync(value, at, document, positions, reader.Nodes, read.Diagnostics, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Validates a value that was read or computed before, whose diagnostics have no position.</summary>
	/// <param name="value">The value.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the value with its defaults, or every violation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
	public ValueTask<LodeReadResult> ValidateAsync(LodeNode value, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(value);
		cancellationToken.ThrowIfCancellationRequested();
		Measure measure = new Measures().Of(value);
		int nodes = (int)Math.Min(measure.Values, int.MaxValue);
		return CheckAsync(value, default, new SourceDocument(default, null, null), null, nodes, [], cancellationToken);
	}

	// The defaults of every field are completed once, so that validating only copies them.
	private static async ValueTask CompleteDefaultsAsync(
		SchemaDocumentParser parser,
		LodeLimits limits,
		Evaluator evaluator,
		DiagnosticBag diagnostics,
		SourceDocument document,
		CancellationToken cancellationToken)
	{
		EvaluationLimits budget = new(limits, limits.MaxValidationSteps, DiagnosticCodes.GBLD0023);
		Validator validator = new(parser.Model, budget, evaluator, diagnostics, document, null, true, cancellationToken);
		foreach (FieldSyntax field in parser.Defaulted)
		{
			await validator.CompleteAsync(field).ConfigureAwait(false);
		}
	}

	private async ValueTask<LodeReadResult> CheckAsync(
		LodeNode value,
		TextPosition at,
		SourceDocument document,
		SourcePositions? positions,
		int nodes,
		IReadOnlyList<LodeDiagnostic> warnings,
		CancellationToken cancellationToken)
	{
		LodeLimits limits = _options.Limits ?? new LodeLimits();
		DiagnosticBag diagnostics = new(limits.MaxDiagnostics, document.Source);
		foreach (LodeDiagnostic warning in warnings)
		{
			diagnostics.Add(warning);
		}

		if (_options.TypeName is not { } name || !_names.Types.TryGetValue(name, out Declaration? declaration))
		{
			diagnostics.Add(document.Report(DiagnosticCodes.GBLD0510, at, DiagnosticFactory.Clean(_options.TypeName ?? string.Empty, 80)));
			return new LodeReadResult(null, diagnostics.ToList());
		}

		EvaluationLimits budget = new(limits, limits.MaxValidationSteps, DiagnosticCodes.GBLD0023);
		Evaluator evaluator = new(new LodeEvaluationOptions { Limits = limits }, budget, cancellationToken);
		Validator validator = new(_model, budget, evaluator, diagnostics, document, positions, false, cancellationToken);
		try
		{
			if (!budget.TryCountNodes(nodes))
			{
				throw new EvaluationException(document.Report(DiagnosticCodes.GBLD0012, at, DiagnosticFactory.Text(limits.MaxNodes)));
			}

			LodeNode result = await validator.RunAsync(declaration, new Item(value, at, null, 1)).ConfigureAwait(false);
			return new LodeReadResult(diagnostics.HasErrors ? null : result, diagnostics.ToList());
		}
		catch (EvaluationException failed)
		{
			diagnostics.Add(failed.Diagnostic);
			return new LodeReadResult(null, diagnostics.ToList());
		}
	}
}
