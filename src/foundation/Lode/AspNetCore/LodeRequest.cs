// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// What reading one request body gave.
/// </summary>
/// <param name="Succeeded">Whether the body was bound.</param>
/// <param name="Value">The value.</param>
/// <param name="Diagnostics">The diagnostics.</param>
/// <param name="Failure">The response that answers the request when the body was not bound.</param>
internal sealed record LodeRequest(bool Succeeded, object? Value, IReadOnlyList<LodeDiagnostic> Diagnostics, IResult? Failure)
{
	/// <summary>Reads and binds the body of a request as input from an untrusted sender.</summary>
	/// <param name="context">The request.</param>
	/// <param name="type">The type to bind.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns what was read.</returns>
	public static async ValueTask<LodeRequest> ReadAsync(HttpContext context, Type type, CancellationToken cancellationToken = default)
	{
		LodeAspNetCoreOptions options = LodeAspNetCoreOptions.For(context);
		LodeSerializerContext serializer = options.ContextOf(type);
		// The context was chosen because it holds the type.
		LodeTypeInfo info = serializer.GetTypeInfo(type)!;
		if (!Negotiation.Accepts(context.Request.ContentType, options.Profile))
		{
			return Failed([], new ProblemResult(StatusCodes.Status415UnsupportedMediaType, []));
		}

		int most = options.Limits.MaxDocumentBytes;
		ArrayBufferWriter<byte>? body = context.Request.ContentLength > most
			? null
			: await ReadBodyAsync(context.Request.Body, most, cancellationToken).ConfigureAwait(false);
		if (body is null)
		{
			string largest = DiagnosticFactory.Text(most);
			return Failed([DiagnosticFactory.Create(DiagnosticCodes.GBLD0010, 0, 0, -1, string.Empty, null, largest)]);
		}

		SourcePositions positions = new();
		LodeReadResult read = options.Profile == LodeProfile.Full
			? await LodeEvaluator.EvaluateAsync(body.WrittenMemory, SchemaDirectivePolicy.Full(options), cancellationToken).ConfigureAwait(false)
			: ReadData(body.WrittenSpan, options, positions);
		if (read.Document is null)
		{
			return Failed(read.Diagnostics);
		}

		(bool succeeded, object? value, IReadOnlyList<LodeDiagnostic> diagnostics) =
			LodeSerializer.Bind(info, read.Document, positions, body.WrittenSpan, serializer, options.Limits, options.RejectUnknownTags, null, read.Diagnostics);
		return succeeded ? new LodeRequest(true, value, diagnostics, null) : Failed(diagnostics);
	}

	private static LodeRequest Failed(IReadOnlyList<LodeDiagnostic> diagnostics, IResult? failure = null)
		=> new(false, null, diagnostics, failure ?? LodeProblemDetails.FromDiagnostics(diagnostics));

	private static LodeReadResult ReadData(ReadOnlySpan<byte> utf8, LodeAspNetCoreOptions options, SourcePositions positions)
	{
		Utf8LodeReader reader = new(utf8, SchemaDirectivePolicy.Data(options)) { Positions = positions };
		return reader.ReadDocument();
	}

	// No more than one byte past the limit is read, whatever the request says its length is.
	private static async ValueTask<ArrayBufferWriter<byte>?> ReadBodyAsync(Stream body, int most, CancellationToken cancellationToken)
	{
		ArrayBufferWriter<byte> read = new();
		while (read.WrittenCount <= most)
		{
			Memory<byte> space = read.GetMemory(1);
			int wanted = (int)Math.Min(Math.Min(space.Length, 81920), most + 1L - read.WrittenCount);
			int count = await body.ReadAsync(space[..wanted], cancellationToken).ConfigureAwait(false);
			if (count == 0)
			{
				return read;
			}

			read.Advance(count);
		}

		return null;
	}
}
