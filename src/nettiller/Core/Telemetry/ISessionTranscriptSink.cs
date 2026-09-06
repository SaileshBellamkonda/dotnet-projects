// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Receives the transcript of device sessions: the plug-in point for storing what a session wrote and read, in a file, a blob store or a log service.
/// </summary>
/// <remarks>
/// <para>
/// Transcripts are off unless a sink is registered. A sink is a singleton; it opens one <see cref="ISessionTranscript"/> per session. The session hands it scrubbed text only (see <see cref="TranscriptEntry"/>), so a sink
/// never needs to know a secret and a consumer's sink cannot leak one.
/// </para>
/// <para>
/// <b>Contract.</b> A transcript is best effort and never part of the result of a session: <see cref="OpenAsync"/> and <see cref="ISessionTranscript.AppendAsync"/> must not throw for a failure of the store (the file is
/// full, the service is down); they report it in their own way and drop what they cannot keep. They honour the cancellation token only while they wait for each other.
/// </para>
/// <para>
/// <b>Time.</b> The session waits for each entry at most <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>. A sink that takes longer has failed like one that threw: the session ends once with the fixed failure of the
/// transcript, nothing more is sent to the sink, and the entry that was left behind is not waited for any more. The time counts from the moment the sink has returned its task: a sink that blocks its calling thread before it
/// returns it (a blocking call, sync-over-async) cannot be interrupted, and holds the session for as long as it blocks. A sink that cannot keep up must drop entries itself instead of making the session wait.
/// </para>
/// </remarks>
public interface ISessionTranscriptSink
{
	/// <summary>Opens the transcript of one session.</summary>
	/// <param name="session">What the sink may know about the session.</param>
	/// <param name="cancellationToken">A token that cancels the wait for the store; see the remarks of the interface.</param>
	/// <returns>The transcript; dispose it when the session ends.</returns>
	ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default);
}

/// <summary>
/// The transcript of one session, opened by an <see cref="ISessionTranscriptSink"/>.
/// </summary>
/// <remarks>
/// <para>
/// Entries may be appended from several threads (a read loop and a writer); the transcript serializes them. Disposing it flushes what it holds and closes the store; appending after it was disposed does nothing.
/// </para>
/// </remarks>
public interface ISessionTranscript : IAsyncDisposable
{
	/// <summary>Appends one entry.</summary>
	/// <param name="entry">The entry; its text is already scrubbed.</param>
	/// <param name="cancellationToken">A token that cancels the wait for other appends, which then throws <see cref="OperationCanceledException"/>. Pass <see cref="CancellationToken.None"/> for the closing entries of a session that is being canceled.</param>
	/// <returns>A task that completes when the entry was accepted (or dropped).</returns>
	ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default);
}
