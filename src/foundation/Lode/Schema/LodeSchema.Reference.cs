// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text.RegularExpressions;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Schema;

/// <content>Documents that name their schema.</content>
public sealed partial class LodeSchema
{
	// The name of a fetched schema while it is used, which tells its diagnostics from those of the document.
	private const string FETCHED = "\0schema";

	// What a resolver that ignores the cancellation gets on top before it is left.
	private static readonly TimeSpan _grace = TimeSpan.FromSeconds(1);

	/// <summary>Validates a document against the schema that its <c>%schema</c> directive names.</summary>
	/// <param name="utf8">The bytes of the document, in the data profile.</param>
	/// <param name="options">The options; <see cref="LodeSchemaOptions.SchemaResolver"/> loads the schema.</param>
	/// <param name="sourceName">The path or address of the document, or <see langword="null"/> when it has none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the value with its defaults, or the diagnostics.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
	/// <remarks>
	/// <para>
	/// The author of the document chooses what is loaded, so this is for documents of senders that the program trusts to
	/// choose. It is never for a request body: validate that with a schema that the program loaded. The fragment of the
	/// reference names the type, and without one <see cref="LodeSchemaOptions.TypeName"/> does.
	/// </para>
	/// <para>
	/// The schema that is fetched has no import resolver, so an <c>import</c> in it is <c>GBLD0410</c>:
	/// <see cref="LodeSchemaOptions.ImportResolver"/> serves the schemas that the program loads itself. Its diagnostics
	/// keep their code and position, and carry no excerpt, path or text of the schema.
	/// </para>
	/// </remarks>
	public static async ValueTask<LodeReadResult> ValidateReferencedAsync(
		ReadOnlyMemory<byte> utf8,
		LodeSchemaOptions options,
		string? sourceName = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);
		cancellationToken.ThrowIfCancellationRequested();
		LodeLimits limits = options.Limits ?? new LodeLimits();
		SourcePositions positions = new();
		Utf8LodeReader reader = new(utf8.Span, new LodeReaderOptions { Limits = limits, SourceName = sourceName }) { Positions = positions };
		LodeReadResult read = reader.ReadDocument();
		if (read.Document is not { } value)
		{
			return read;
		}

		SourceDocument document = new(utf8, sourceName, null);
		string? written = reader.SchemaReference;
		TextPosition at = written is null ? new TextPosition(1, 1, 0) : reader.SchemaReferenceAt;
		int hash = written?.LastIndexOf('#') ?? -1;
		// A '#' was found only in a reference that is there.
		string reference = hash < 0 ? written ?? string.Empty : written![..hash];
		string? typeName = hash < 0 ? options.TypeName : written![(hash + 1)..];
		string shown = DiagnosticFactory.Clean(reference, 80);
		List<LodeDiagnostic> warnings = [.. read.Diagnostics];

		// The reader is a ref struct, so what is needed of it later is taken before the first wait.
		string? pin = reader.SchemaPin;
		int nodes = reader.Nodes;

		LodeReadResult Refuse(string code, params ReadOnlySpan<string> values)
		{
			DiagnosticBag bag = new(limits.MaxDiagnostics, sourceName);
			foreach (LodeDiagnostic warning in warnings)
			{
				bag.Add(warning);
			}

			bag.Add(document.Report(code, at, values));
			return new LodeReadResult(null, bag.ToList());
		}

		if (written is null || options.SchemaResolver is not { } resolver)
		{
			return Refuse(DiagnosticCodes.GBLD0511, shown);
		}

		if (typeName is null)
		{
			return Refuse(DiagnosticCodes.GBLD0510, string.Empty);
		}

		long started = TimeProvider.System.GetTimestamp();
		(LodeSchemaResolveResult? answer, bool late) = await AskAsync(resolver, reference, sourceName, limits, cancellationToken).ConfigureAwait(false);
		TimeSpan spent = TimeProvider.System.GetElapsedTime(started);
		if (late)
		{
			return Refuse(DiagnosticCodes.GBLD0025, limits.ResolveTimeout.ToString());
		}

		if (answer?.Status == LodeSchemaResolveStatus.Blocked)
		{
			return Refuse(DiagnosticCodes.GBLD0512, shown);
		}

		if (answer?.Status == LodeSchemaResolveStatus.TooLarge || answer?.Content.Length > limits.MaxSchemaBytes)
		{
			return Refuse(DiagnosticCodes.GBLD0514, DiagnosticFactory.Text(limits.MaxSchemaBytes));
		}

		if (answer is not { Status: LodeSchemaResolveStatus.Loaded })
		{
			return Refuse(DiagnosticCodes.GBLD0511, shown);
		}

		// The pin is that of the bytes as they were received, and nothing of other bytes is read.
		if (pin is not null && !Convert.ToHexString(SHA256.HashData(answer.Content.Span)).Equals(pin, StringComparison.OrdinalIgnoreCase))
		{
			return Refuse(DiagnosticCodes.GBLD0513);
		}

		LodeSchemaOptions settings = new()
		{
			TypeName = typeName,
			Limits = limits,
			SourceName = FETCHED,
		};
		LodeSchemaLoadResult loaded = await LoadAsync(answer.Content, settings, new Spent(1, utf8.Length, spent), cancellationToken).ConfigureAwait(false);

		// The sender chose what was fetched, and must not read it, or learn where it was found, from what is reported.
		warnings.AddRange(loaded.Diagnostics.Select(diagnostic => Hide(diagnostic, shown)));
		if (loaded.Schema is not { } schema)
		{
			return new LodeReadResult(null, warnings);
		}

		if (!schema._names.Types.ContainsKey(typeName))
		{
			return Refuse(DiagnosticCodes.GBLD0510, DiagnosticFactory.Clean(typeName, 80));
		}

		TextPosition root = positions.Values.GetValueOrDefault(value, new TextPosition(1, 1, 0));
		LodeReadResult result = await schema.CheckAsync(value, root, document, positions, nodes, warnings, cancellationToken).ConfigureAwait(false);
		return new LodeReadResult(
			result.Document,
			[.. result.Diagnostics.Select(diagnostic => diagnostic.Source == FETCHED ? Hide(diagnostic, shown) : diagnostic)]);
	}

	// The values of the codes of limits are numbers of the program; those of every other code can be text of the schema.
	private static LodeDiagnostic Hide(LodeDiagnostic diagnostic, string reference)
	{
		bool ofLimit = string.CompareOrdinal(diagnostic.Code, DiagnosticCodes.GBLD0010) >= 0
			&& string.CompareOrdinal(diagnostic.Code, DiagnosticCodes.GBLD0029) <= 0;
		string template = DiagnosticFactory.Describe(diagnostic.Code).Template;
		string message = ofLimit ? diagnostic.Message : Placeholder().Replace(template, "...");
		return diagnostic with { Message = message, Excerpt = string.Empty, Path = null, Source = reference };
	}

	// A part of a message template that takes a value.
	[GeneratedRegex("<[^>]*>", RegexOptions.NonBacktracking)]
	private static partial Regex Placeholder();

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of a resolver is GBLD0511.")]
	private static async Task<(LodeSchemaResolveResult? Answer, bool Late)> AskAsync(
		ILodeSchemaResolver resolver,
		string reference,
		string? source,
		LodeLimits limits,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(limits.ResolveTimeout);
		abandon.CancelAfter(limits.ResolveTimeout + _grace);
		try
		{
			CancellationToken token = timeout.Token;
			Task<LodeSchemaResolveResult> call = Task.Run(() => resolver.ResolveAsync(reference, source, limits.MaxSchemaBytes, token).AsTask(), CancellationToken.None);
			LodeSchemaResolveResult answer = await call.WaitAsync(abandon.Token).ConfigureAwait(false);
			return (answer, timeout.IsCancellationRequested);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			return (null, timeout.IsCancellationRequested);
		}
	}
}
