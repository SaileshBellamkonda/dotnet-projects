// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The transcript of one session as <see cref="RecordingTranscriptSink"/> keeps it: the entries in the order they were appended, until the session closes the transcript.
/// </summary>
/// <remarks>
/// <para>
/// The entries are the scrubbed text the session hands to a sink: a secret of the connection is already masked. Entries are appended from the read loop and from the writer, so the transcript serializes them with a lock;
/// appending after the transcript was disposed does nothing, as the contract of <see cref="ISessionTranscript"/> says.
/// </para>
/// </remarks>
public sealed class RecordedTranscript : ISessionTranscript
{
	private readonly Lock _sync = new();

	private readonly List<TranscriptEntry> _entries = [];

	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="RecordedTranscript"/> class.</summary>
	/// <param name="info">What the session told the sink about itself.</param>
	/// <exception cref="ArgumentNullException"><paramref name="info"/> is <see langword="null"/>.</exception>
	internal RecordedTranscript(TranscriptSessionInfo info)
	{
		ArgumentNullException.ThrowIfNull(info);

		Info = info;
	}

	/// <summary>Gets what the session told the sink about itself.</summary>
	/// <value>The identifier of the session, its device type and its kind.</value>
	public TranscriptSessionInfo Info { get; }

	/// <summary>Gets the entries appended so far.</summary>
	/// <value>A copy of the entries, in the order they were appended.</value>
	public IReadOnlyList<TranscriptEntry> Entries
	{
		get
		{
			lock (_sync)
			{
				return [.. _entries];
			}
		}
	}

	/// <summary>Gets whether the session has closed the transcript.</summary>
	/// <value><see langword="true"/> once <see cref="DisposeAsync"/> was called.</value>
	public bool IsDisposed
	{
		get
		{
			lock (_sync)
			{
				return _disposed;
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		lock (_sync)
		{
			if (!_disposed)
			{
				_entries.Add(entry);
			}
		}

		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		lock (_sync)
		{
			_disposed = true;
		}

		return ValueTask.CompletedTask;
	}
}
