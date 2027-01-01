// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>A command that counts what it is sent, can stop consuming it, and notes how much had arrived when the end of the input did.</summary>
internal sealed class SinkDevice : IDisposable
{
	internal const string COMMAND = "sink";

	private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly TaskCompletionSource _endOfInput = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private long _received;

	private long _receivedBeforeEndOfInput = -1;

	/// <summary>Gets a task that completes when the end of the input arrived.</summary>
	/// <value>The task.</value>
	internal Task EndOfInput => _endOfInput.Task;

	/// <summary>Gets the bytes received so far.</summary>
	/// <value>The number of bytes.</value>
	internal long Received => Interlocked.Read(ref _received);

	/// <summary>Gets the bytes that had arrived when the end of the input did.</summary>
	/// <value>The number of bytes, or -1 while the end of the input has not arrived.</value>
	internal long ReceivedBeforeEndOfInput => Interlocked.Read(ref _receivedBeforeEndOfInput);

	/// <summary>Offers the exec requests of the server to this device.</summary>
	/// <param name="channel">The channel of the request.</param>
	/// <param name="command">The command text.</param>
	/// <param name="cancellationToken">A token that ends with the server.</param>
	/// <returns>The program of the channel when the command is the sink; otherwise <see langword="null"/>.</returns>
	internal Task? Handle(LibraryChannel channel, string command, CancellationToken cancellationToken) =>
		string.Equals(command, COMMAND, StringComparison.Ordinal)
			? Task.Run(() => ConsumeAsync(channel, cancellationToken), CancellationToken.None)
			: null;

	/// <summary>Lets the device consume again.</summary>
	internal void Open() => _ = _open.TrySetResult();

	/// <inheritdoc/>
	public void Dispose() => Open();

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The end of the connection or of the server ends the program, however it shows.")]
	private async Task ConsumeAsync(LibraryChannel channel, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[32 * 1024];
		try
		{
			// While the device is shut nothing is read, so the window of the client fills.
			await _open.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			int read;
			while ((read = await channel.Stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
			{
				_ = Interlocked.Add(ref _received, read);
				await _open.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			}

			_ = Interlocked.Exchange(ref _receivedBeforeEndOfInput, Interlocked.Read(ref _received));
			_ = _endOfInput.TrySetResult();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
