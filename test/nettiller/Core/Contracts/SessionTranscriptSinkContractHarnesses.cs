// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Runs the transcript sink contract against <see cref="FileSessionTranscriptSink"/>: the harness gives the sink a directory of its own and reads the NDJSON files back with <see cref="TranscriptReader"/>.
/// </summary>
internal sealed class FileSessionTranscriptSinkHarness : ISessionTranscriptSinkContractHarness
{
	private readonly TempDirectory _temp = new();

	private readonly ManualTimeProvider _time = new();

	/// <summary>Initializes a new instance of the <see cref="FileSessionTranscriptSinkHarness"/> class.</summary>
	public FileSessionTranscriptSinkHarness()
	{
		Sink = new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = _temp.Combine("transcripts") }, _time);
	}

	/// <inheritdoc/>
	public SessionTranscriptSinkContractCapabilities Capabilities { get; } = new() { CanFailStore = true };

	/// <inheritdoc/>
	public ISessionTranscriptSink Sink { get; }

	/// <inheritdoc/>
	public async ValueTask<IReadOnlyList<TranscriptEntry>> ReadStoredAsync(TranscriptSessionInfo session, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		string directory = _temp.Combine("transcripts");
		if (!Directory.Exists(directory))
		{
			return [];
		}

		try
		{
			SessionRecording recording = await TranscriptReader.ReadSessionAsync(directory, session.SessionId, cancellationToken);
			return recording.Entries;
		}
		catch (FileNotFoundException)
		{
			// The sink creates a file when the first entry arrives: a session that was given no entry has none.
			return [];
		}
	}

	/// <inheritdoc/>
	public ValueTask<ISessionTranscriptSink> CreateSinkWithFailingStoreAsync(CancellationToken cancellationToken)
	{
		// A directory below a file cannot be created, whatever the platform.
		string blocker = _temp.WriteFile("blocker", [1]);
		return ValueTask.FromResult<ISessionTranscriptSink>(new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = Path.Combine(blocker, "transcripts") }, _time));
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		_temp.Dispose();
		return ValueTask.CompletedTask;
	}
}

/// <summary>
/// Runs the transcript sink contract against <see cref="MemorySessionTranscriptSink"/>, the sink that the tests of the plugin API use.
/// </summary>
internal sealed class MemorySessionTranscriptSinkHarness : ISessionTranscriptSinkContractHarness
{
	private readonly MemoryTranscriptStore _store = new();

	/// <summary>Initializes a new instance of the <see cref="MemorySessionTranscriptSinkHarness"/> class.</summary>
	public MemorySessionTranscriptSinkHarness()
	{
		Sink = new MemorySessionTranscriptSink(_store);
	}

	/// <inheritdoc/>
	public SessionTranscriptSinkContractCapabilities Capabilities { get; } = new() { CanFailStore = true };

	/// <inheritdoc/>
	public ISessionTranscriptSink Sink { get; }

	/// <inheritdoc/>
	public ValueTask<IReadOnlyList<TranscriptEntry>> ReadStoredAsync(TranscriptSessionInfo session, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		return ValueTask.FromResult(_store.Read(session.SessionId));
	}

	/// <inheritdoc/>
	public ValueTask<ISessionTranscriptSink> CreateSinkWithFailingStoreAsync(CancellationToken cancellationToken) =>
		ValueTask.FromResult<ISessionTranscriptSink>(new MemorySessionTranscriptSink(_store, failing: true));

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// Runs the transcript sink contract against <see cref="CompositeSessionTranscriptSink"/> over two memory sinks: a composite is a sink like any other, so it keeps the contract; the harness reads back what the first
/// member holds and the scenarios cover the fan-out through that.
/// </summary>
internal sealed class CompositeSessionTranscriptSinkHarness : ISessionTranscriptSinkContractHarness
{
	private readonly MemoryTranscriptStore _first = new();

	private readonly MemoryTranscriptStore _second = new();

	/// <summary>Initializes a new instance of the <see cref="CompositeSessionTranscriptSinkHarness"/> class.</summary>
	public CompositeSessionTranscriptSinkHarness()
	{
		Sink = new CompositeSessionTranscriptSink([new MemorySessionTranscriptSink(_first), new MemorySessionTranscriptSink(_second)], TimeProvider.System, TimeSpan.FromSeconds(10));
	}

	/// <inheritdoc/>
	public SessionTranscriptSinkContractCapabilities Capabilities { get; } = new() { CanFailStore = true };

	/// <inheritdoc/>
	public ISessionTranscriptSink Sink { get; }

	/// <inheritdoc/>
	public ValueTask<IReadOnlyList<TranscriptEntry>> ReadStoredAsync(TranscriptSessionInfo session, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		IReadOnlyList<TranscriptEntry> first = _first.Read(session.SessionId);
		IReadOnlyList<TranscriptEntry> second = _second.Read(session.SessionId);

		// Both members must hold the same entries: a difference is reported as the entries the first member holds missing from the second, which the scenario then judges as a loss.
		return ValueTask.FromResult<IReadOnlyList<TranscriptEntry>>(first.SequenceEqual(second) ? first : []);
	}

	/// <inheritdoc/>
	public ValueTask<ISessionTranscriptSink> CreateSinkWithFailingStoreAsync(CancellationToken cancellationToken) =>
		ValueTask.FromResult<ISessionTranscriptSink>(new CompositeSessionTranscriptSink(
			[new MemorySessionTranscriptSink(_first, failing: true), new MemorySessionTranscriptSink(_second, failing: true)],
			TimeProvider.System,
			TimeSpan.FromSeconds(10)));

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
