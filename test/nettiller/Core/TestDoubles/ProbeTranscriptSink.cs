// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A transcript sink that a test can steer in every call: it counts what it was asked, and it can throw, hang, fault or answer late at each step, so the tests of the composite and of the plugin API judge what happens to the other
/// sinks around it.
/// </summary>
internal class ProbeTranscriptSink : ISessionTranscriptSink
{
	private readonly Lock _gate = new();

	private readonly List<ProbeTranscript> _transcripts = [];

	private int _opens;

	/// <summary>Gets how many times <see cref="OpenAsync"/> was called.</summary>
	public int Opens => Volatile.Read(ref _opens);

	/// <summary>Gets or sets an exception thrown synchronously by <see cref="OpenAsync"/>.</summary>
	public Exception? OpenThrows { get; set; }

	/// <summary>Gets or sets an exception that the task returned by <see cref="OpenAsync"/> faults with.</summary>
	public Exception? OpenFaults { get; set; }

	/// <summary>Gets or sets a task that the answer of <see cref="OpenAsync"/> waits for.</summary>
	public Task? OpenGate { get; set; }

	/// <summary>Gets or sets what each transcript of this sink throws from an append, by the number of entries it kept so far.</summary>
	public Func<int, Exception?>? AppendThrows { get; set; }

	/// <summary>Gets or sets a task that each append of each transcript waits for.</summary>
	public Task? AppendGate { get; set; }

	/// <summary>Gets or sets a task that each disposal of each transcript waits for.</summary>
	public Task? DisposeGate { get; set; }

	/// <summary>Gets or sets an exception that each disposal throws.</summary>
	public Exception? DisposeThrows { get; set; }

	/// <summary>Gets or sets whether the transcripts report themselves faulted after the first append.</summary>
	public bool FaultAfterFirstAppend { get; set; }

	/// <summary>Gets or sets whether an append throws when its token is cancelled.</summary>
	public bool ObservesCancellation { get; set; }

	/// <summary>Gets a snapshot of the transcripts that were opened.</summary>
	public IReadOnlyList<ProbeTranscript> Transcripts
	{
		get
		{
			lock (_gate)
			{
				return [.. _transcripts];
			}
		}
	}

	/// <summary>Gets the first transcript that was opened.</summary>
	public ProbeTranscript First => Transcripts[0];

	/// <inheritdoc/>
	public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _opens);
		if (OpenThrows is { } thrown)
		{
			throw thrown;
		}

		if (OpenFaults is null && OpenGate is null)
		{
			return ValueTask.FromResult<ISessionTranscript>(Create(session));
		}

		return new ValueTask<ISessionTranscript>(OpenLaterAsync(session));
	}

	private async Task<ISessionTranscript> OpenLaterAsync(TranscriptSessionInfo session)
	{
		if (OpenGate is { } gate)
		{
			await gate.ConfigureAwait(false);
		}

		return OpenFaults is { } fault ? throw fault : Create(session);
	}

	private ProbeTranscript Create(TranscriptSessionInfo session)
	{
		ProbeTranscript transcript = new(this, session);
		lock (_gate)
		{
			_transcripts.Add(transcript);
		}

		return transcript;
	}
}

/// <summary>
/// The transcript of <see cref="ProbeTranscriptSink"/>.
/// </summary>
internal sealed class ProbeTranscript : ISessionTranscript, ISessionTranscriptFaults
{
	private readonly ProbeTranscriptSink _sink;

	private readonly Lock _gate = new();

	private readonly List<TranscriptEntry> _entries = [];

	private int _appendCalls;

	private int _disposals;

	private volatile bool _faulted;

	/// <summary>Initializes a new instance of the <see cref="ProbeTranscript"/> class.</summary>
	/// <param name="sink">The sink that opened the transcript.</param>
	/// <param name="session">The session the transcript was opened for.</param>
	public ProbeTranscript(ProbeTranscriptSink sink, TranscriptSessionInfo session)
	{
		_sink = sink;
		Session = session;
	}

	/// <summary>Gets the session the transcript was opened for.</summary>
	public TranscriptSessionInfo Session { get; }

	/// <summary>Gets how many times <see cref="AppendAsync"/> was called, whatever it did.</summary>
	public int AppendCalls => Volatile.Read(ref _appendCalls);

	/// <summary>Gets how many times the transcript was disposed.</summary>
	public int Disposals => Volatile.Read(ref _disposals);

	/// <summary>Gets a snapshot of the entries the transcript kept, in order.</summary>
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

	/// <summary>Gets the text of the entries of one direction, joined.</summary>
	/// <param name="direction">The direction.</param>
	/// <returns>The joined text.</returns>
	public string TextOf(TranscriptDirection direction) => string.Concat(Entries.Where(entry => entry.Direction == direction).Select(static entry => entry.Text));

	/// <inheritdoc/>
	public bool IsFaulted => _faulted;

	/// <inheritdoc/>
	public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _appendCalls);
		if (_sink.ObservesCancellation)
		{
			cancellationToken.ThrowIfCancellationRequested();
		}

		if (_sink.AppendGate is { } gate)
		{
			return new ValueTask(AppendAfterAsync(gate, entry, cancellationToken));
		}

		Keep(entry);
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_ = Interlocked.Increment(ref _disposals);
		if (_sink.DisposeGate is { } gate)
		{
			await gate.ConfigureAwait(false);
		}

		if (_sink.DisposeThrows is { } thrown)
		{
			throw thrown;
		}
	}

	private async Task AppendAfterAsync(Task gate, TranscriptEntry entry, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		Keep(entry);
	}

	private void Keep(TranscriptEntry entry)
	{
		lock (_gate)
		{
			if (_sink.AppendThrows?.Invoke(_entries.Count) is { } thrown)
			{
				throw thrown;
			}

			_entries.Add(entry);
			if (_sink.FaultAfterFirstAppend)
			{
				_faulted = true;
			}
		}
	}
}
