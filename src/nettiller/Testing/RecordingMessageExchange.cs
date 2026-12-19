// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // typed messages are experimental

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Records the messages of an exchange that a function makes, so that <see cref="ReplayMessageTransport"/> can answer them later.
/// </summary>
/// <param name="transcript">The transcript of the operation, which redacts what it records.</param>
/// <param name="exchange">The function that sends a request of an operation, with its correlation, and returns the reply.</param>
[Experimental("GBNP0003", Message = "Typed message replay is experimental: no protocol package uses it yet and it may change in a minor release.")]
public sealed class RecordingMessageExchange(IOperationTranscript transcript, Func<string, string?, OperationPayload, CancellationToken, ValueTask<OperationPayload>> exchange)
{
	private readonly IOperationTranscript _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));

	private readonly Func<string, string?, OperationPayload, CancellationToken, ValueTask<OperationPayload>> _exchange = exchange ?? throw new ArgumentNullException(nameof(exchange));

	/// <summary>Records the request, makes the exchange and records the reply.</summary>
	/// <param name="operation">The name of the operation.</param>
	/// <param name="correlation">What ties the reply to the request, or <see langword="null"/>.</param>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to cancel the exchange.</param>
	/// <returns>The reply.</returns>
	public async ValueTask<OperationPayload> ExchangeAsync(string operation, string? correlation, OperationPayload request, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);
		ArgumentNullException.ThrowIfNull(request);

		_transcript.Record(TranscriptDirection.Write, request, correlation);
		OperationPayload reply = await _exchange(operation, correlation, request, cancellationToken).ConfigureAwait(false);
		_transcript.Record(TranscriptDirection.Read, reply, correlation);
		return reply;
	}
}
