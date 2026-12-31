// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Lode.Http;

/// <summary>
/// Reads the body of a response as input from an untrusted sender: no more than the size limit is read, the data profile
/// applies, and nothing the body names is loaded.
/// </summary>
internal static class LodeResponseReader
{
	/// <summary>Binds the value of a body.</summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="content">The body.</param>
	/// <param name="status">The status of the response, when known.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value and the warnings.</returns>
	/// <exception cref="LodeHttpException">Thrown when the body cannot be read or bound.</exception>
	public static async Task<LodeDeserializeResult<T>> ReadAsync<T>(HttpContent content, HttpStatusCode? status, LodeSerializerContext context, CancellationToken cancellationToken)
	{
		if (!LodeMediaType.IsLode(content.Headers.ContentType))
		{
			throw new LodeHttpException("The response is not a Lode document.", status, []);
		}

		LodeLimits limits = context.Options.Limits ?? new LodeLimits();
		ArrayBufferWriter<byte> body = await ReadBytesAsync(content, limits.MaxDocumentBytes, status, cancellationToken).ConfigureAwait(false)
			?? throw new LodeHttpException(
				"The response is larger than the limit.",
				status,
				[DiagnosticFactory.Create(DiagnosticCodes.GBLD0010, 0, 0, -1, string.Empty, null, DiagnosticFactory.Text(limits.MaxDocumentBytes))]);
		return Bind<T>(body.WrittenSpan, status, context, limits);
	}

	/// <summary>Makes the exception of a response whose status does not signal success.</summary>
	/// <param name="response">The response.</param>
	/// <param name="context">The context, whose limits apply to the problem details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exception.</returns>
	public static async Task<LodeHttpException> FailureAsync(HttpResponseMessage response, LodeSerializerContext context, CancellationToken cancellationToken)
	{
		LodeLimits limits = context.Options.Limits ?? new LodeLimits();
		IReadOnlyList<LodeDiagnostic> diagnostics = [];
		if (string.Equals(response.Content.Headers.ContentType?.MediaType, "application/problem+json", StringComparison.OrdinalIgnoreCase)
			&& await ReadBytesAsync(response.Content, limits.MaxDocumentBytes, response.StatusCode, cancellationToken).ConfigureAwait(false) is { } body)
		{
			diagnostics = Diagnostics(body.WrittenMemory, limits.MaxDiagnostics);
		}

		string message = string.Create(CultureInfo.InvariantCulture, $"The request failed with status {(int)response.StatusCode}.");
		return new LodeHttpException(message, response.StatusCode, diagnostics);
	}

	// A %schema directive is never resolved and is reported as ignored, as for a request body.
	private static LodeDeserializeResult<T> Bind<T>(ReadOnlySpan<byte> utf8, HttpStatusCode? status, LodeSerializerContext context, LodeLimits limits)
	{
		LodeTypeInfo<T> info = context.GetTypeInfo<T>()
			?? throw new InvalidOperationException($"The context holds no metadata for '{typeof(T)}'.");
		SourcePositions positions = new();
		Utf8LodeReader reader = new(utf8, new LodeReaderOptions { Limits = limits, Lenient = context.Options.Lenient, IgnoresSchema = true }) { Positions = positions };
		LodeReadResult read = reader.ReadDocument();
		IReadOnlyList<LodeDiagnostic> diagnostics = read.Diagnostics;
		if (read.Document is not null)
		{
			(bool succeeded, object? value, diagnostics) =
				LodeSerializer.Bind(info, read.Document, positions, utf8, context, limits, context.Options.RejectUnknownTags, null, read.Diagnostics);
			if (succeeded)
			{
				return new LodeDeserializeResult<T>(true, (T?)value, diagnostics);
			}
		}

		string? code = diagnostics.FirstOrDefault(d => d.Severity == LodeDiagnosticSeverity.Error).Code;
		throw new LodeHttpException($"The response could not be read: {code}.", status, diagnostics);
	}

	private static async Task<ArrayBufferWriter<byte>?> ReadBytesAsync(HttpContent content, int most, HttpStatusCode? status, CancellationToken cancellationToken)
	{
		try
		{
			Stream stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
			await using (stream.ConfigureAwait(false))
			{
				ArrayBufferWriter<byte> read = new();
				while (read.WrittenCount <= most)
				{
					cancellationToken.ThrowIfCancellationRequested();
					Memory<byte> space = read.GetMemory(1);
					int wanted = (int)Math.Min(Math.Min(space.Length, 81920), most + 1L - read.WrittenCount);
					int count = await stream.ReadAsync(space[..wanted], cancellationToken).ConfigureAwait(false);
					if (count == 0)
					{
						return read;
					}

					read.Advance(count);
				}

				return null;
			}
		}
		catch (Exception exception) when (exception is IOException or InvalidDataException)
		{
			// A read that a cancellation broke off is a cancellation, not a fault of the response.
			cancellationToken.ThrowIfCancellationRequested();
			throw new LodeHttpException("The body of the response could not be received.", status, exception);
		}
	}

	// The body is what another program sent: a member of an unexpected kind is left out, not trusted.
	private static List<LodeDiagnostic> Diagnostics(ReadOnlyMemory<byte> json, int most)
	{
		List<LodeDiagnostic> diagnostics = [];
		try
		{
			using JsonDocument document = JsonDocument.Parse(json);
			if (document.RootElement.ValueKind != JsonValueKind.Object
				|| !document.RootElement.TryGetProperty("diagnostics", out JsonElement list)
				|| list.ValueKind != JsonValueKind.Array)
			{
				return diagnostics;
			}

			foreach (JsonElement item in list.EnumerateArray())
			{
				if (diagnostics.Count == most)
				{
					break;
				}

				if (item.ValueKind == JsonValueKind.Object && Text(item, "code") is { } code)
				{
					LodeDiagnosticSeverity severity = Text(item, "severity") switch
					{
						"Info" => LodeDiagnosticSeverity.Info,
						"Warning" => LodeDiagnosticSeverity.Warning,
						_ => LodeDiagnosticSeverity.Error,
					};
					diagnostics.Add(new LodeDiagnostic(code, severity, Text(item, "message") ?? string.Empty, Number(item, "line", 0), Number(item, "column", 0), Number(item, "byteOffset", -1), Text(item, "excerpt") ?? string.Empty, Text(item, "path")));
				}
			}
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Not JSON, or text that is not valid UTF-16: the status alone describes the failure.
		}

		return diagnostics;
	}

	private static string? Text(JsonElement item, string name)
		=> item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static int Number(JsonElement item, string name, int missing)
		=> item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : missing;
}
