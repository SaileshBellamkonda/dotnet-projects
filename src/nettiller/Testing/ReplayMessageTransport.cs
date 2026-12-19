// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // typed messages are experimental

using System.Text;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Answers the typed messages of a protocol from a recording of a session, without a device.
/// </summary>
/// <remarks>
/// <para>
/// A recorded exchange is a request followed by the reply with the same operation and correlation. A request is answered by the exchange of its operation whose recorded request it matches, the one with its correlation first,
/// whatever the order in which the requests arrive; each exchange answers once.
/// </para>
/// <para>
/// <see cref="ReplayMode.Strict"/> fails the first request that matches no exchange. <see cref="ReplayMode.Tolerant"/> records the difference and answers with the only exchange of the operation that is left, and fails when
/// there is none or more than one. The differences are in <see cref="Mismatches"/>.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "Typed message replay is experimental: no protocol package uses it yet and it may change in a minor release.")]
public sealed class ReplayMessageTransport
{
	private const string UNEXPECTED_MESSAGE = "The replayed device was sent a message that the recording does not hold.";

	private const string NOT_RPC_MESSAGE = "The recording is not a session of typed messages, so it cannot answer messages.";

	private const string WITHHELD_MESSAGE = "The recording holds a message whose body was not recorded, so it cannot be replayed.";

	private const string TOO_LARGE_MESSAGE = "The recording is larger than a replay reads.";

	private const string NOT_TEXT_MESSAGE = "The recording is not UTF-8 text.";

	private const string WITHHELD_PREFIX = "[payload withheld: ";

	private const int MAX_BYTES = 16 * 1024 * 1024;

	private const int MAX_MISMATCHES = 1000;

	private const int MAX_TEXT = 512;

	// The longest correlation that a recording keeps.
	private const int MAX_CORRELATION = 128;

	private readonly Lock _state = new();

	private readonly List<Exchange> _exchanges;

	private readonly List<MessageReplayMismatch> _mismatches = [];

	private readonly ReplayMode _mode;

	private readonly IPayloadMatcher _matcher;

	private readonly SecretMasker _masker;

	private readonly NameBasedPayloadRedactor _redactor;

	private ReplayMessageTransport(List<Exchange> exchanges, ReplayMode mode, IPayloadMatcher matcher, SecretMasker masker)
	{
		_exchanges = exchanges;
		_mode = mode;
		_matcher = matcher;
		_masker = masker;
		_redactor = new NameBasedPayloadRedactor(new PayloadRedactionOptions(), masker);
	}

	/// <summary>Gets the requests that matched no recorded exchange.</summary>
	/// <value>A copy, in the order they arrived; no more than a thousand are kept.</value>
	public IReadOnlyList<MessageReplayMismatch> Mismatches
	{
		get
		{
			lock (_state)
			{
				return [.. _mismatches];
			}
		}
	}

	/// <summary>Reads a recording of typed messages. The recording is untrusted input: it is read up to 16 MiB.</summary>
	/// <param name="rpcTranscript">The transcript of one session of typed messages, as the file sink writes it. The stream is not closed.</param>
	/// <param name="mode"><see cref="ReplayMode.Strict"/> or <see cref="ReplayMode.Tolerant"/>.</param>
	/// <param name="matcher">How requests are compared; <see langword="null"/> for a <see cref="CanonicalPayloadMatcher"/>.</param>
	/// <param name="masker">The secrets that are masked in a request before it is compared or reported; <see langword="null"/> for none. The values of secret names are redacted in a report anyway.</param>
	/// <param name="cancellationToken">A token to cancel the read.</param>
	/// <returns>The transport.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The mode is not one of the two.</exception>
	/// <exception cref="InvalidDataException">The recording is not a complete session of typed messages with every body, or is too large or not a transcript.</exception>
	public static async ValueTask<ReplayMessageTransport> FromTranscriptAsync(
		Stream rpcTranscript, ReplayMode mode, IPayloadMatcher? matcher = null, SecretMasker? masker = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(rpcTranscript);
		if (mode is not (ReplayMode.Strict or ReplayMode.Tolerant))
		{
			throw new ArgumentOutOfRangeException(nameof(mode), mode, "Typed messages are replayed strictly or tolerantly.");
		}

		string text = await ReadTextAsync(rpcTranscript, cancellationToken).ConfigureAwait(false);
		using StringReader reader = new(text);
		SessionRecording recording = await TranscriptReader.ReadAsync(reader, cancellationToken).ConfigureAwait(false);
		return new ReplayMessageTransport(ExchangesOf(recording), mode, matcher ?? new CanonicalPayloadMatcher(), masker ?? SecretMasker.Empty);
	}

	/// <summary>Answers a request from the recording.</summary>
	/// <param name="operation">The name of the operation.</param>
	/// <param name="correlation">What ties the reply to the request, or <see langword="null"/>.</param>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The recorded reply. Its format is read from its text.</returns>
	/// <exception cref="ReplayMismatchException">The recording holds no exchange that answers the request.</exception>
	public ValueTask<OperationPayload> ReplyAsync(string operation, string? correlation, OperationPayload request, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);
		ArgumentNullException.ThrowIfNull(request);
		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled<OperationPayload>(cancellationToken);
		}

		string? wanted = correlation is null ? null : Cut(_masker.Mask(correlation), MAX_CORRELATION);
		OperationPayload sent = request with { Content = _masker.Mask(request.Content) };
		lock (_state)
		{
			// A stable order: the exchanges of the correlation first, each group in the order of the recording.
			Exchange[] candidates =
			[
				.. _exchanges.Where(exchange => !exchange.Used && string.Equals(exchange.Operation, operation, StringComparison.Ordinal))
					.OrderByDescending(exchange => string.Equals(exchange.Correlation, wanted, StringComparison.Ordinal)),
			];
			Exchange? answer = Array.Find(candidates, exchange => _matcher.Matches(new OperationPayload(sent.Format, exchange.Request), sent));
			if (answer is null)
			{
				Report(operation, wanted, candidates.Length > 0 ? candidates[0].Request : string.Empty, request);
				answer = _mode == ReplayMode.Tolerant && candidates.Length == 1 ? candidates[0] : throw new ReplayMismatchException(UNEXPECTED_MESSAGE) { Mode = _mode };
			}

			answer.Used = true;
			return ValueTask.FromResult(new OperationPayload(FormatOf(answer.Reply), answer.Reply));
		}
	}

	private static async Task<string> ReadTextAsync(Stream source, CancellationToken cancellationToken)
	{
		using MemoryStream held = new();
		byte[] buffer = new byte[64 * 1024];
		int read;
		while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
		{
			if (held.Length + read > MAX_BYTES)
			{
				throw new InvalidDataException(TOO_LARGE_MESSAGE);
			}

			await held.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
		}

		try
		{
			return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(held.GetBuffer(), 0, (int)held.Length);
		}
		catch (DecoderFallbackException ex)
		{
			throw new InvalidDataException(NOT_TEXT_MESSAGE, ex);
		}
	}

	private static List<Exchange> ExchangesOf(SessionRecording recording)
	{
		if (recording.Session.Kind != TranscriptKind.Rpc)
		{
			throw new InvalidDataException(NOT_RPC_MESSAGE);
		}

		if (recording.IsTruncated)
		{
			throw new InvalidDataException(ReplayScript.TRUNCATED_MESSAGE);
		}

		List<Exchange> exchanges = [];
		List<TranscriptEntry> waiting = [];
		foreach (TranscriptEntry entry in recording.Entries)
		{
			if (entry.OriginalLength is not null)
			{
				throw new InvalidDataException(ReplayScript.CUT_MESSAGE);
			}

			int asked = waiting.FindIndex(request => string.Equals(request.Operation, entry.Operation, StringComparison.Ordinal) && string.Equals(request.Correlation, entry.Correlation, StringComparison.Ordinal));
			if (entry.Direction == TranscriptDirection.Write)
			{
				waiting.Add(entry);
			}
			else if (entry.Direction == TranscriptDirection.Read && asked >= 0)
			{
				TranscriptEntry request = waiting[asked];
				waiting.RemoveAt(asked);
				if (IsWithheld(request.Text) || IsWithheld(entry.Text))
				{
					throw new InvalidDataException(WITHHELD_MESSAGE);
				}

				exchanges.Add(new Exchange(request.Operation ?? string.Empty, request.Correlation, request.Text ?? string.Empty, entry.Text ?? string.Empty));
			}
			else if (entry.Direction == TranscriptDirection.Error && asked >= 0)
			{
				waiting.RemoveAt(asked);
			}
		}

		return exchanges.Count > 0 ? exchanges : throw new InvalidDataException(ReplayScript.EMPTY_MESSAGE);
	}

	private static bool IsWithheld(string? text) => text?.StartsWith(WITHHELD_PREFIX, StringComparison.Ordinal) == true;

	// A recording keeps no format, so it is told from the first character.
	private static PayloadFormat FormatOf(string text)
	{
		ReadOnlySpan<char> body = text.AsSpan().TrimStart();
		return body.IsEmpty ? PayloadFormat.Text : body[0] switch
		{
			'<' => PayloadFormat.Xml,
			'{' or '[' => PayloadFormat.Json,
			_ => PayloadFormat.Text,
		};
	}

	private static string Cut(string text, int length) =>
		text.Length <= length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

	// The caller holds the lock. The request is redacted before it is kept: a payload that cannot be redacted is withheld.
	private void Report(string operation, string? correlation, string expected, OperationPayload request)
	{
		if (_mismatches.Count < MAX_MISMATCHES)
		{
			string actual = _redactor.Redact(request, new PayloadRedactionContext("replay", operation, IsRequest: true)).Content;
			_mismatches.Add(new MessageReplayMismatch(Cut(operation, MAX_CORRELATION), correlation, Cut(_masker.Mask(expected), MAX_TEXT), Cut(actual, MAX_TEXT)));
		}
	}

	private sealed class Exchange(string operation, string? correlation, string request, string reply)
	{
		public string Operation { get; } = operation;

		public string? Correlation { get; } = correlation;

		public string Request { get; } = request;

		public string Reply { get; } = reply;

		public bool Used { get; set; }
	}
}
