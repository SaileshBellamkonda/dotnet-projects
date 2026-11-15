// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// Runs the transcript sink contract against <see cref="RecordingTranscriptSink"/>: a new sink for every scenario, and the stored entries read back from the transcripts the sink keeps.
/// </summary>
/// <remarks>The sink keeps its sessions in memory, so its store cannot fail and the scenario that needs a failing store is skipped (<c>CanFailStore</c> is off); it keeps order and is not bounded.</remarks>
internal sealed class SampleTranscriptSinkContractHarness : ISessionTranscriptSinkContractHarness
{
	private readonly RecordingTranscriptSink _sink = new();

	/// <inheritdoc/>
	public SessionTranscriptSinkContractCapabilities Capabilities { get; } = new();

	/// <inheritdoc/>
	public ISessionTranscriptSink Sink => _sink;

	/// <inheritdoc/>
	public ValueTask<IReadOnlyList<TranscriptEntry>> ReadStoredAsync(TranscriptSessionInfo session, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		IReadOnlyList<TranscriptEntry> entries = [.. _sink.Sessions.Where(transcript => transcript.Info.SessionId == session.SessionId).SelectMany(static transcript => transcript.Entries)];
		return ValueTask.FromResult(entries);
	}

	/// <inheritdoc/>
	public ValueTask<ISessionTranscriptSink> CreateSinkWithFailingStoreAsync(CancellationToken cancellationToken) =>
		throw new NotSupportedException("The store of the sink is memory, which cannot fail; the harness says so with CanFailStore.");

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
