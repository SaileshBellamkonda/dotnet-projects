// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A transport that hands out the text a test queued for it and remembers what was written to it, how often it was disposed and whether it is alive. It implements the transport interface only, so it stands for a transport that
/// cannot be aborted and knows nothing about the device.
/// </summary>
internal class TransportDouble : IDeviceTransport
{
	private readonly Queue<string> _reads = new();

	private readonly List<string> _writes = [];

	/// <summary>Gets what was written to the transport, in order.</summary>
	/// <value>One entry for each call to <see cref="WriteAsync"/>.</value>
	internal IReadOnlyList<string> Writes => _writes;

	/// <summary>Gets how many times the transport was disposed.</summary>
	/// <value>The number of calls to <see cref="DisposeAsync"/> so far.</value>
	internal int Disposals { get; private set; }

	/// <summary>Gets the token of the last write.</summary>
	/// <value>The token that <see cref="WriteAsync"/> was last called with.</value>
	internal CancellationToken WriteToken { get; private set; }

	/// <summary>Gets the token of the last wait.</summary>
	/// <value>The token that <see cref="WaitForDataAsync"/> was last called with.</value>
	internal CancellationToken WaitToken { get; private set; }

	/// <summary>Gets the timeout of the last wait.</summary>
	/// <value>The timeout that <see cref="WaitForDataAsync"/> was last called with, or <see langword="null"/> before the first call.</value>
	internal TimeSpan? WaitTimeout { get; private set; }

	/// <summary>Gets how many times the transport was waited on.</summary>
	/// <value>The number of calls to <see cref="WaitForDataAsync"/> so far.</value>
	internal int WaitCalls { get; private set; }

	/// <summary>Gets or sets the failure that every write throws, after the token was looked at and before the text is kept.</summary>
	/// <value>The exception to throw, or <see langword="null"/> (the default) for writes that succeed.</value>
	internal Exception? FailWriteWith { get; set; }

	/// <summary>Gets or sets what runs when a write has succeeded.</summary>
	/// <value>The action, or <see langword="null"/> for none.</value>
	internal Action? AfterWrite { get; set; }

	/// <summary>Gets or sets the list that receives <c>inner</c> when the transport is disposed, so a test sees in what order several things were disposed.</summary>
	/// <value>The list, or <see langword="null"/> for none.</value>
	internal List<string>? Events { get; set; }

	/// <summary>Gets or sets whether the transport reports itself alive.</summary>
	/// <value><see langword="true"/> until a test sets it to <see langword="false"/>.</value>
	internal bool Alive { get; set; } = true;

	/// <inheritdoc/>
	public bool IsAlive => Alive;

	/// <summary>Queues text for the next read.</summary>
	/// <param name="text">The text.</param>
	internal void Enqueue(string text) => _reads.Enqueue(text);

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		WriteToken = cancellationToken;
		cancellationToken.ThrowIfCancellationRequested();
		if (FailWriteWith is { } failure)
		{
			throw failure;
		}

		_writes.Add(data);
		AfterWrite?.Invoke();
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		StringBuilder text = new();
		while (_reads.TryDequeue(out string? piece))
		{
			_ = text.Append(piece);
		}

		return text.ToString();
	}

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		WaitCalls++;
		WaitTimeout = timeout;
		WaitToken = cancellationToken;
		cancellationToken.ThrowIfCancellationRequested();
		return ValueTask.FromResult(_reads.Count > 0);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		Disposals++;
		Events?.Add("inner");
		return ValueTask.CompletedTask;
	}
}
