// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A transcript sink that keeps every entry in memory, and can be made to fail, so a test can judge what a session recorded and how it behaves when the store does not work.
/// </summary>
internal sealed class RecordingTranscriptSink : ISessionTranscriptSink
{
	private readonly Lock _gate = new();

	private readonly List<TranscriptSessionInfo> _opened = [];

	/// <summary>Gets the transcript this sink hands out; one per sink, which is enough for a test of one session.</summary>
	public RecordingTranscript Transcript { get; } = new();

	/// <summary>Gets or sets the exception <see cref="OpenAsync"/> throws, or <see langword="null"/> for none.</summary>
	public Exception? OpenFailure { get; set; }

	/// <summary>Gets a snapshot of what the sink was asked to open, in order.</summary>
	public IReadOnlyList<TranscriptSessionInfo> Opened
	{
		get
		{
			lock (_gate)
			{
				return [.. _opened];
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		if (OpenFailure is { } failure)
		{
			throw failure;
		}

		lock (_gate)
		{
			_opened.Add(session);
		}

		return ValueTask.FromResult<ISessionTranscript>(Transcript);
	}
}

/// <summary>
/// The transcript of <see cref="RecordingTranscriptSink"/>.
/// </summary>
internal sealed class RecordingTranscript : ISessionTranscript, ISessionTranscriptFaults
{
	private readonly Lock _gate = new();

	private readonly List<TranscriptEntry> _entries = [];

	private int _disposals;

	/// <summary>Gets a snapshot of the entries, in order.</summary>
	public IReadOnlyList<TranscriptEntry> Entries
	{
		get
		{
			lock (_gate)
			{
				return [.. _entries];
			}
		}
	}

	/// <summary>Gets the text of the read entries, joined.</summary>
	public string ReadText => TextOf(TranscriptDirection.Read);

	/// <summary>Gets the text of the write entries, joined.</summary>
	public string WriteText => TextOf(TranscriptDirection.Write);

	/// <summary>Gets how many times the transcript was disposed.</summary>
	public int Disposals => Volatile.Read(ref _disposals);

	/// <summary>Gets or sets a function that decides, from the number of entries kept so far, what an append throws; <see langword="null"/> for no failure.</summary>
	public Func<int, Exception?>? FailAppend { get; set; }

	/// <summary>Gets or sets what <see cref="IsFaulted"/> reports.</summary>
	public bool IsFaulted { get; set; }

	/// <summary>Gets or sets a task that <see cref="DisposeAsync"/> waits for, so a test can make the close hang.</summary>
	public Task? DisposeGate { get; set; }

	/// <summary>Gets or sets a task that <see cref="AppendAsync"/> waits for before it keeps the entry, so a test can make the store hang. An append that is started while the gate is <see langword="null"/> does not wait.</summary>
	public Task? AppendGate { get; set; }

	/// <inheritdoc/>
	public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		if (AppendGate is { } gate)
		{
			return AppendAfterAsync(gate, entry);
		}

		Keep(entry);
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_ = Interlocked.Increment(ref _disposals);
		if (DisposeGate is { } gate)
		{
			await gate.ConfigureAwait(false);
		}
	}

	private async ValueTask AppendAfterAsync(Task gate, TranscriptEntry entry)
	{
		await gate.ConfigureAwait(false);
		Keep(entry);
	}

	private void Keep(TranscriptEntry entry)
	{
		lock (_gate)
		{
			if (FailAppend?.Invoke(_entries.Count) is { } failure)
			{
				throw failure;
			}

			_entries.Add(entry);
		}
	}

	private string TextOf(TranscriptDirection direction)
	{
		lock (_gate)
		{
			return string.Concat(_entries.Where(entry => entry.Direction == direction).Select(static entry => entry.Text));
		}
	}
}
