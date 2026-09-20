// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="ISessionTranscriptSink"/> supplies to <see cref="SessionTranscriptSinkContractScenarios"/>: the sink, a way to read back what its store holds, and, when it can, a sink whose
/// store fails.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the sink side of the seam only: what a sink and its transcript do with the entries they are given. What a session does with a sink that fails (it ends once with a fixed failure) belongs to the
/// recorder of the session, which has its own tests. The scenarios always dispose a transcript before they read it back, so a store that is only complete after the transcript closed is read correctly.
/// </para>
/// <para>
/// The harness is created for one scenario and disposed after it, so it can own a directory, a database or a connection of its own.
/// </para>
/// </remarks>
public interface ISessionTranscriptSinkContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the sink.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	SessionTranscriptSinkContractCapabilities Capabilities { get; }

	/// <summary>Gets the sink under test, as the package registers it.</summary>
	/// <value>The sink; it is shared by all transcripts of the scenario.</value>
	ISessionTranscriptSink Sink { get; }

	/// <summary>Reads back what the store of <see cref="Sink"/> holds for one session.</summary>
	/// <param name="session">The session whose transcript was opened with <see cref="Sink"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the stored entries of the session, in the order the store holds them, empty when the store holds none. The offset is kept at least to the millisecond; the text is the text that was appended, and a missing text may come back as <see langword="null"/> or as an empty string.</returns>
	ValueTask<IReadOnlyList<TranscriptEntry>> ReadStoredAsync(TranscriptSessionInfo session, CancellationToken cancellationToken);

	/// <summary>Creates a sink of the same implementation whose store always fails.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the sink; the harness disposes whatever it created for it. It is only called when <see cref="SessionTranscriptSinkContractCapabilities.CanFailStore"/> is <see langword="true"/>.</returns>
	ValueTask<ISessionTranscriptSink> CreateSinkWithFailingStoreAsync(CancellationToken cancellationToken);
}
