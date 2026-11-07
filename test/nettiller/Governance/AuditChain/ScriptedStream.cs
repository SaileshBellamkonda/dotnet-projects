// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// A destination in memory that a test can make fail, hold or count: it keeps what was written, and the number of writes, flushes and disposals.
/// </summary>
internal sealed class ScriptedStream : MemoryStream
{
	private int _writeCalls;

	private int _flushCalls;

	private int _disposals;

	/// <summary>Gets or sets what a write throws: it gets the number of the write (the first is 1) and returns the exception to throw or <see langword="null"/> to let the write through.</summary>
	/// <value>The script of failures; by default no write fails.</value>
	internal Func<int, Exception?> Failure { get; set; } = static _ => null;

	/// <summary>Gets or sets what a write leaves behind when it fails half way: it gets the number of the write (the first is 1) and returns the number of bytes that reach the stream before the write throws, or <see langword="null"/> for a write that does not tear.</summary>
	/// <value>The script of tears; by default no write tears.</value>
	internal Func<int, int?> Tear { get; set; } = static _ => null;

	/// <summary>Gets or sets what a flush throws: it gets the number of the flush (the first is 1) and returns the exception to throw or <see langword="null"/> to let the flush through.</summary>
	/// <value>The script of failures; by default no flush fails.</value>
	internal Func<int, Exception?> FlushFailure { get; set; } = static _ => null;

	/// <summary>Gets or sets what reading the length throws, or <see langword="null"/> to give the length.</summary>
	/// <value>The failure; by default none.</value>
	internal Exception? LengthFailure { get; set; }

	/// <summary>Gets or sets what a seek throws, or <see langword="null"/> to seek.</summary>
	/// <value>The failure; by default none.</value>
	internal Exception? SeekFailure { get; set; }

	/// <summary>Gets or sets the task that every write waits for before it writes, or <see langword="null"/> to write at once.</summary>
	/// <value>The hold on the writes.</value>
	internal TaskCompletionSource? Hold { get; set; }

	/// <summary>Gets the task that completes when the first write has started.</summary>
	/// <value>The task.</value>
	internal TaskCompletionSource WriteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets the number of writes that were started.</summary>
	/// <value>The count.</value>
	internal int WriteCalls => Volatile.Read(ref _writeCalls);

	/// <summary>Gets the number of flushes.</summary>
	/// <value>The count.</value>
	internal int FlushCalls => Volatile.Read(ref _flushCalls);

	/// <summary>Gets the number of times the stream was disposed.</summary>
	/// <value>The count.</value>
	internal int Disposals => Volatile.Read(ref _disposals);

	/// <inheritdoc/>
	public override long Length => LengthFailure is { } failure ? throw failure : base.Length;

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin loc) => SeekFailure is { } failure ? throw failure : base.Seek(offset, loc);

	/// <inheritdoc/>
	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int number = Interlocked.Increment(ref _writeCalls);
		_ = WriteStarted.TrySetResult();
		if (Hold is { } hold)
		{
			await hold.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
		}

		if (Failure(number) is { } failure)
		{
			throw failure;
		}

		if (Tear(number) is { } kept)
		{
			await base.WriteAsync(buffer[..kept], cancellationToken);
			throw new IOException("the write was cut off");
		}

		await base.WriteAsync(buffer, cancellationToken);
	}

	/// <inheritdoc/>
	public override Task FlushAsync(CancellationToken cancellationToken)
	{
		int number = Interlocked.Increment(ref _flushCalls);
		return FlushFailure(number) is { } failure ? Task.FromException(failure) : base.FlushAsync(cancellationToken);
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		_ = Interlocked.Increment(ref _disposals);
		base.Dispose(disposing);
	}
}
