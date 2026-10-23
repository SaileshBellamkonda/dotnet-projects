// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The store behind <see cref="MemorySessionTranscriptSink"/>: the entries of every session it was given, which a harness reads back.
/// </summary>
internal sealed class MemoryTranscriptStore
{
	private readonly Lock _gate = new();

	private readonly Dictionary<Guid, List<TranscriptEntry>> _sessions = [];

	/// <summary>Adds one entry to a session.</summary>
	/// <param name="sessionId">The session.</param>
	/// <param name="entry">The entry.</param>
	public void Add(Guid sessionId, TranscriptEntry entry)
	{
		lock (_gate)
		{
			if (!_sessions.TryGetValue(sessionId, out List<TranscriptEntry>? entries))
			{
				entries = [];
				_sessions[sessionId] = entries;
			}

			entries.Add(entry);
		}
	}

	/// <summary>Reads the entries of a session.</summary>
	/// <param name="sessionId">The session.</param>
	/// <returns>A snapshot, in the order they were added; empty for a session the store does not know.</returns>
	public IReadOnlyList<TranscriptEntry> Read(Guid sessionId)
	{
		lock (_gate)
		{
			return _sessions.TryGetValue(sessionId, out List<TranscriptEntry>? entries) ? [.. entries] : [];
		}
	}
}

/// <summary>
/// A transcript sink over memory that keeps the contract: it serializes appends, does nothing after it was disposed, and, when its store is made to fail, drops what it is given without throwing and reports the loss through
/// <see cref="ISessionTranscriptFaults"/>, like the file sink does.
/// </summary>
/// <param name="store">Where the entries go.</param>
/// <param name="failing">Whether the store fails: every entry is dropped.</param>
internal sealed class MemorySessionTranscriptSink(MemoryTranscriptStore store, bool failing = false) : ISessionTranscriptSink
{
	private readonly List<MemorySessionTranscript> _opened = [];

	/// <summary>Gets the store.</summary>
	public MemoryTranscriptStore Store { get; } = store;

	/// <summary>Gets the transcripts that were opened, in order.</summary>
	public IReadOnlyList<MemorySessionTranscript> Transcripts
	{
		get
		{
			lock (_opened)
			{
				return [.. _opened];
			}
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transcript and disposes it when the session ends.")]
	public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		MemorySessionTranscript transcript = new(Store, session.SessionId, failing);
		lock (_opened)
		{
			_opened.Add(transcript);
		}

		return ValueTask.FromResult<ISessionTranscript>(transcript);
	}
}

/// <summary>
/// The transcript of <see cref="MemorySessionTranscriptSink"/>.
/// </summary>
/// <param name="store">Where the entries go.</param>
/// <param name="sessionId">The session.</param>
/// <param name="failing">Whether the store fails.</param>
internal sealed class MemorySessionTranscript(MemoryTranscriptStore store, Guid sessionId, bool failing) : ISessionTranscript, ISessionTranscriptFaults
{
	private readonly Lock _gate = new();

	private bool _disposed;

	private bool _faulted;

	private int _disposals;

	/// <summary>Gets how many times the transcript was disposed.</summary>
	public int Disposals => Volatile.Read(ref _disposals);

	/// <inheritdoc/>
	public bool IsFaulted
	{
		get
		{
			lock (_gate)
			{
				return _faulted;
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return ValueTask.CompletedTask;
			}

			if (failing)
			{
				_faulted = true;
				return ValueTask.CompletedTask;
			}

			store.Add(sessionId, entry);
		}

		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		_ = Interlocked.Increment(ref _disposals);
		lock (_gate)
		{
			_disposed = true;
		}

		return ValueTask.CompletedTask;
	}
}
