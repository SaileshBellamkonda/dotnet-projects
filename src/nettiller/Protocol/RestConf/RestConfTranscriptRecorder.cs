// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Writes the requests and the answers of one operation to the transcript of its lease, as one text each, with the bodies redacted.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9110 section 6 for the shape of a message; the text, which keeps what a replay and a reader need and no more, is none (GoldBull design).
/// </para>
/// <para>
/// A request is its method and path, the headers of the closed set that the client sends and, after an empty line, its body. An answer is <c>HTTP</c> and its status, the headers of the closed set that the exchange
/// returns and, after an empty line, its body. The query is not recorded: it can name nodes and key values that no redactor judges. No header of the credentials is recorded, because the exchange adds them after
/// the client has made the request. The key values of the lists that are named as secret are replaced in the path, in the <c>Location</c> header and in the targets of a YANG Patch.
/// </para>
/// <para>
/// A body passes <see cref="IPayloadRedactor"/> of the protocol, which masks the leaves with a redacted name in both encodings, and is then masked once more for the secrets of the call: the credentials, the values
/// of the request that the redactor hid, which a device can repeat under another name, and the key values of the secret lists. A body that cannot be redacted (it does not parse, it is neither JSON nor XML, it is not
/// UTF-8, or it holds more secrets than are searched for) is recorded as the length of the body only, never as it came; Core then keeps the envelope of the message, and a replay refuses the recording.
/// Core cuts what is longer than a transcript entry and says so in the entry.
/// </para>
/// <para>
/// A request that fails is recorded as an error of its correlation, with the kind of the failure. The recorder writes nothing for a lease without a transcript, and does not do the work of making the text.
/// </para>
/// </remarks>
internal sealed class RestConfTranscriptRecorder
{
	private static readonly string[] _recordedHeaders = ["Accept", "Accept-Patch", "Allow", "Content-Type", "ETag", "If-Match", "If-Unmodified-Since", "Last-Modified", "Location"];

	private static readonly PayloadRedactionOptions _noNames = NoNames();

	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly string _operation;

	/// <summary>Initializes a new instance of the <see cref="RestConfTranscriptRecorder"/> class.</summary>
	/// <param name="transcript">The handle of the operation.</param>
	/// <param name="operation">The name of the operation, which the redactor is told.</param>
	/// <param name="redactor">The redactor of the payloads of the protocol.</param>
	/// <param name="lists">The lists whose keys are secret.</param>
	/// <param name="pathSecrets">The key values of the secret lists in what the request names.</param>
	/// <param name="secrets">Creates the masker of the secrets of the call from the secrets of its request, or <see langword="null"/> when none is known.</param>
	internal RestConfTranscriptRecorder(
		IOperationTranscript transcript,
		string operation,
		IPayloadRedactor redactor,
		RestConfSecretLists lists,
		IReadOnlyList<string> pathSecrets,
		Func<IReadOnlyList<string>, SecretMasker>? secrets)
	{
		ArgumentNullException.ThrowIfNull(transcript);
		ArgumentNullException.ThrowIfNull(operation);
		ArgumentNullException.ThrowIfNull(redactor);
		ArgumentNullException.ThrowIfNull(lists);
		ArgumentNullException.ThrowIfNull(pathSecrets);

		Transcript = transcript;
		_operation = operation;
		Redactor = redactor;
		Lists = lists;
		PathSecrets = pathSecrets;
		Secrets = secrets;
	}

	/// <summary>Gets the handle of the operation.</summary>
	internal IOperationTranscript Transcript { get; }

	/// <summary>Gets the redactor of the payloads of the protocol.</summary>
	internal IPayloadRedactor Redactor { get; }

	/// <summary>Gets the lists whose keys are secret.</summary>
	internal RestConfSecretLists Lists { get; }

	/// <summary>Gets the key values of the secret lists in what the request names.</summary>
	internal IReadOnlyList<string> PathSecrets { get; }

	/// <summary>Gets what creates the masker of the secrets of a call.</summary>
	internal Func<IReadOnlyList<string>, SecretMasker>? Secrets { get; }

	/// <summary>Finds the secrets that an answer can echo: those of the body, which the redactor hides, and the key values of the path.</summary>
	/// <param name="body">The body of the request.</param>
	/// <param name="contentType">The <c>Content-Type</c> of the request.</param>
	/// <returns>The values, or <see langword="null"/> when there are more than are searched for.</returns>
	internal IReadOnlyList<string>? RequestSecrets(ReadOnlyMemory<byte> body, string? contentType) => RestConfRequestSecrets.Of(body, contentType, Redactor, PathSecrets);

	/// <summary>Makes the payload that stands for a request.</summary>
	/// <param name="method">The method.</param>
	/// <param name="resource">The path and query of the resource.</param>
	/// <param name="headers">The headers.</param>
	/// <param name="body">The body.</param>
	/// <returns>The payload: its text, or the length of its body when that could not be redacted.</returns>
	internal OperationPayload RequestPayload(HttpMethod method, string resource, IReadOnlyDictionary<string, string> headers, ReadOnlyMemory<byte> body) =>
		RequestPayload(method, resource, headers, body, RequestSecrets(body, headers.GetValueOrDefault("Content-Type")));

	/// <summary>Makes the payload that stands for an answer.</summary>
	/// <param name="answer">The answer.</param>
	/// <param name="requestSecrets">The secrets of the request, <see langword="null"/> when there are too many.</param>
	/// <returns>The payload: its text, or the length of its body when that could not be redacted.</returns>
	internal OperationPayload ResponsePayload(RestConfMessage answer, IReadOnlyList<string>? requestSecrets)
	{
		ArgumentNullException.ThrowIfNull(answer);
		string head = $"HTTP {answer.StatusCode.ToString(CultureInfo.InvariantCulture)}{HeaderLines(answer.Headers)}";
		return Compose(head, answer.Body, answer.Headers.GetValueOrDefault("Content-Type"), isRequest: false, requestSecrets);
	}

	/// <summary>Records a request, sends it and records the answer, or the kind of the failure.</summary>
	/// <param name="correlation">What ties the answer to the request.</param>
	/// <param name="method">The method.</param>
	/// <param name="resource">The path and query of the resource.</param>
	/// <param name="headers">The headers.</param>
	/// <param name="body">The body.</param>
	/// <param name="send">Sends the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer.</returns>
	/// <exception cref="NetTillerException">The request failed, or the transcript could not be kept.</exception>
	internal async Task<RestConfMessage> ExchangeAsync(
		string correlation, HttpMethod method, string resource, IReadOnlyDictionary<string, string> headers, ReadOnlyMemory<byte> body, Func<Task<RestConfMessage>> send)
	{
		ArgumentNullException.ThrowIfNull(send);
		if (!Transcript.IsRecording)
		{
			return await send().ConfigureAwait(false);
		}

		IReadOnlyList<string>? secrets = RequestSecrets(body, headers.GetValueOrDefault("Content-Type"));
		Transcript.Record(TranscriptDirection.Write, RequestPayload(method, resource, headers, body, secrets), correlation);
		RestConfMessage answer;
		try
		{
			answer = await send().ConfigureAwait(false);
		}
		catch (NetTillerException ex)
		{
			Transcript.RecordError(correlation, ex.FailureKind);
			throw;
		}

		Transcript.Record(TranscriptDirection.Read, ResponsePayload(answer, secrets), correlation);
		return answer;
	}

	private static string HeaderLines(IReadOnlyDictionary<string, string> headers)
	{
		StringBuilder lines = new();
		foreach (string name in _recordedHeaders)
		{
			if (headers.TryGetValue(name, out string? value))
			{
				_ = lines.Append('\n').Append(name).Append(": ").Append(string.Concat(value.Select(static character => char.IsControl(character) ? ' ' : character)));
			}
		}

		return lines.ToString();
	}

	private static PayloadRedactionOptions NoNames()
	{
		PayloadRedactionOptions options = new();
		options.RedactedNames.Clear();
		return options;
	}

	private OperationPayload RequestPayload(HttpMethod method, string resource, IReadOnlyDictionary<string, string> headers, ReadOnlyMemory<byte> body, IReadOnlyList<string>? secrets)
	{
		ArgumentNullException.ThrowIfNull(method);
		ArgumentNullException.ThrowIfNull(resource);
		ArgumentNullException.ThrowIfNull(headers);

		// The query is left out.
		int query = resource.IndexOf('?', StringComparison.Ordinal);
		string head = $"{method.Method} {Lists.Mask(query < 0 ? resource : resource[..query])}{HeaderLines(headers)}";
		return Compose(head, body, headers.GetValueOrDefault("Content-Type"), isRequest: true, secrets);
	}

	private OperationPayload Compose(string head, ReadOnlyMemory<byte> body, string? contentType, bool isRequest, IReadOnlyList<string>? secrets)
	{
		SecretMasker masker = Secrets?.Invoke(secrets ?? []) ?? SecretMasker.Empty;
		string text = masker.Mask(MaskLocation(head));
		if (body.IsEmpty)
		{
			return new OperationPayload(PayloadFormat.Text, text);
		}

		return secrets is not null && Redacted(body, contentType, isRequest, masker) is { } redacted
			? new OperationPayload(PayloadFormat.Text, $"{text}\n\n{redacted}")
			: OperationPayload.Withheld(body.Length);
	}

	// The key values of a secret list in the address that a device returns, in its path, its query and its fragment.
	private string MaskLocation(string head)
	{
		const string LOCATION = "\nLocation: ";
		int start = head.IndexOf(LOCATION, StringComparison.Ordinal);
		if (start < 0)
		{
			return head;
		}

		start += LOCATION.Length;
		int end = head.IndexOf('\n', start);
		end = end < 0 ? head.Length : end;
		return $"{head[..start]}{Lists.MaskUri(head[start..end])}{head[end..]}";
	}

	// The body after the redactor of the protocol and the masking of the secrets of the call, or null when either cannot do it.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong, the body is left out of the transcript; it must never come back unredacted.")]
	private string? Redacted(ReadOnlyMemory<byte> body, string? contentType, bool isRequest, SecretMasker masker)
	{
		PayloadFormat? format = contentType switch
		{
			null => null,
			_ when contentType.Contains("json", StringComparison.OrdinalIgnoreCase) => PayloadFormat.Json,
			_ when contentType.Contains("xml", StringComparison.OrdinalIgnoreCase) => PayloadFormat.Xml,
			_ => null,
		};
		if (format is not { } known)
		{
			return null;
		}

		try
		{
			PayloadRedactionContext context = new(RestConfOptions.PROTOCOL_KEY, _operation, isRequest);
			OperationPayload named = Redactor.Redact(new OperationPayload(known, _strictUtf8.GetString(body.Span)), context);
			if (named.IsWithheld)
			{
				return null;
			}

			// The values of the call are masked by their value, so that a device that repeats one under another name does not bring it back.
			OperationPayload masked = new NameBasedPayloadRedactor(_noNames, masker).Redact(named, context);
			return masked.IsWithheld ? null : masked.Content;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The exception is dropped: its message can quote the body.
			return null;
		}
	}
}
