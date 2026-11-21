// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A transcript that keeps every entry that was appended to it in memory, so a test reads exactly what a writer was given, and that can be made to fail on an append.
/// </summary>
internal sealed class MemoryTranscript : ISessionTranscript
{
	private readonly List<TranscriptEntry> _entries = [];

	/// <summary>Gets the entries that were appended, in order.</summary>
	/// <value>One entry for each successful call to <see cref="AppendAsync"/>.</value>
	internal IReadOnlyList<TranscriptEntry> Entries => _entries;

	/// <summary>Gets whether the transcript was disposed.</summary>
	/// <value><see langword="true"/> once <see cref="DisposeAsync"/> was called.</value>
	internal bool Disposed { get; private set; }

	/// <summary>Gets or sets the failure that every append throws.</summary>
	/// <value>The exception to throw, or <see langword="null"/> (the default) for appends that succeed.</value>
	internal Exception? FailAppendWith { get; set; }

	/// <summary>Gets or sets a failure that the next append throws and that is then forgotten, so the append after it succeeds.</summary>
	/// <value>The exception to throw once, or <see langword="null"/> (the default).</value>
	internal Exception? FailNextAppendWith { get; set; }

	/// <summary>Gets or sets the list that receives <c>transcript</c> when the transcript is disposed, so a test sees in what order several things were disposed.</summary>
	/// <value>The list, or <see langword="null"/> for none.</value>
	internal List<string>? Events { get; set; }

	/// <summary>Gets or sets the failure that disposing the transcript throws.</summary>
	/// <value>The exception to throw, or <see langword="null"/> (the default) for a disposal that succeeds.</value>
	internal Exception? FailDisposeWith { get; set; }

	/// <inheritdoc/>
	public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		if (FailAppendWith is { } failure)
		{
			throw failure;
		}

		if (FailNextAppendWith is { } once)
		{
			FailNextAppendWith = null;
			throw once;
		}

		_entries.Add(entry);
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		Disposed = true;
		Events?.Add("transcript");
		return FailDisposeWith is { } failure ? throw failure : ValueTask.CompletedTask;
	}
}
